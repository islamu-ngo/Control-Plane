// ABOUTME: Claims durable webhook publications and records Svix publication or reconciliation evidence.
// ABOUTME: Keeps provider calls outside short database transactions and recovers expired claims safely.

using System.Diagnostics;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Observability;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Webhooks;

namespace Event.ControlPlane.Application.Webhooks;

public sealed class OutboundWebhookPublicationProcessor(
    IOutboundWebhookPublicationRepository publications,
    IPartnerWebhookApplicationRepository applications,
    ISvixMessagePublisher publisher,
    IUnitOfWork unitOfWork,
    IAuditWriter auditWriter,
    IUuidGenerator uuidGenerator,
    IClock clock)
{
    public static readonly TimeSpan ClaimLease = SvixAmbiguousAcceptanceContract.ClaimLease;
    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);
    private static readonly TimeSpan ReconciliationDelay = TimeSpan.FromSeconds(30);
    private const int MaximumAttempts = 10;
    private const int InitialRetrySeconds = 5;
    private const int MaximumRetrySeconds = 300;

    public async Task<int> ProcessDueAsync(
        string claimOwner,
        int maximumCount,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(claimOwner) || claimOwner.Length > 200)
        {
            throw new ArgumentException("A bounded publication worker identity is required.", nameof(claimOwner));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumCount);
        var dueAt = clock.UtcNow;
        var ambiguous = await publications.ListAmbiguousDueAsync(dueAt, maximumCount, cancellationToken);
        int remainingCapacity = maximumCount - ambiguous.Count;
        IReadOnlyList<OutboundWebhookPublication> due = remainingCapacity > 0
            ? await publications.ListDueAsync(dueAt, remainingCapacity, cancellationToken)
            : [];
        OutboundWebhookPublication[] candidates = ambiguous.Concat(due)
            .DistinctBy(item => item.Id)
            .Take(maximumCount)
            .ToArray();
        foreach (OutboundWebhookPublication candidate in candidates)
        {
            bool isAmbiguous = candidate.AmbiguousSinceAt is not null;
            DateTimeOffset dueSince = isAmbiguous
                ? candidate.NextAttemptAt ?? candidate.AmbiguousSinceAt!.Value
                : candidate.NextAttemptAt ?? candidate.CreatedAt;
            ControlPlaneTelemetry.RecordWebhookDueAge(isAmbiguous, dueAt - dueSince);
            if (candidate.AmbiguousSinceAt is { } ambiguousSince)
            {
                ControlPlaneTelemetry.RecordWebhookAmbiguityAge(dueAt - ambiguousSince);
            }
        }

        var processed = 0;
        foreach (Guid id in candidates.Select(item => item.Id))
        {
            if (await ProcessOneAsync(id, claimOwner, cancellationToken))
            {
                processed++;
            }
        }

        return processed;
    }

    public async Task<int> PurgeTerminalPayloadsAsync(
        int maximumCount,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumCount);
        DateTimeOffset now = clock.UtcNow;
        IReadOnlyList<OutboundWebhookPublication> due =
            await publications.ListPayloadRetentionDueAsync(
                now.Subtract(Retention),
                maximumCount,
                cancellationToken);
        var purged = 0;
        foreach (OutboundWebhookPublication candidate in due)
        {
            using var activity = ControlPlaneTelemetry.StartWebhookActivity(
                "webhook.purge",
                candidate.CorrelationId,
                candidate.EventId,
                candidate.EventType,
                candidate.TraceParent);
            bool changed = false;
            try
            {
                changed = await unitOfWork.ExecuteInTransactionAsync(
                    async token =>
                    {
                        var current = await publications.GetByIdAsync(candidate.Id, token);
                        if (current is null || !current.TryMarkPayloadPurged(now, Retention))
                        {
                            return false;
                        }

                        publications.ClearCanonicalPayload(current);
                        await AppendPayloadPurgeAuditAsync(current, token);
                        return true;
                    },
                    cancellationToken);
                if (changed)
                {
                    purged++;
                }
            }
            catch (UnitOfWorkConcurrencyException)
            {
                activity?.SetStatus(ActivityStatusCode.Error);
            }

            activity?.SetTag("outcome", changed ? "purged" : "unchanged");
            ControlPlaneTelemetry.RecordWebhookPurge(changed);
        }

        return purged;
    }

    private async Task<bool> ProcessOneAsync(
        Guid publicationId,
        string claimOwner,
        CancellationToken cancellationToken)
    {
        var claimedAt = clock.UtcNow;
        var publication = await publications.TryClaimAsync(
            publicationId,
            claimOwner,
            claimedAt,
            ClaimLease,
            cancellationToken);
        if (publication is null)
        {
            return false;
        }

        using var processingActivity = ControlPlaneTelemetry.StartWebhookActivity(
            "webhook.process",
            publication.CorrelationId,
            publication.EventId,
            publication.EventType,
            publication.TraceParent);

        var application = await applications.GetByPartnerAccountIdAsync(
            publication.PartnerAccountId,
            cancellationToken);
        byte[]? payload = await publications.GetCanonicalPayloadAsync(publication.Id, cancellationToken);
        string? applicationReference = publication.ProviderApplicationReference
            ?? application?.ProviderApplicationReference;
        var attempt = await unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                var current = await publications.GetByIdAsync(publicationId, token)
                    ?? throw new InvalidOperationException("Claimed webhook publication was not found.");
                bool reconcileFirst = current.AmbiguousSinceAt is not null;
                if (reconcileFirst != (current.ReconcileUntil is not null)
                    || reconcileFirst && current.ProviderApplicationReference is null)
                {
                    throw new InvalidOperationException(
                        "The webhook publication acceptance marker is incomplete.");
                }

                current.BeginAttempt(claimOwner, clock.UtcNow);
                if (!reconcileFirst && applicationReference is not null && payload is not null)
                {
                    var now = clock.UtcNow;
                    current.MarkPublishAcceptancePending(
                        claimOwner,
                        applicationReference,
                        now,
                        SvixAmbiguousAcceptanceContract.GetReconcileUntil(now));
                }

                return (
                    Publication: current,
                    ReconcileFirst: reconcileFirst,
                    ClaimedAt: current.ClaimedAt!.Value);
            },
            cancellationToken);
        publication = attempt.Publication;
        applicationReference = publication.ProviderApplicationReference ?? applicationReference;

        if (applicationReference is null || payload is null)
        {
            await CompleteAsync(
                publication,
                claimOwner,
                attempt.ClaimedAt,
                OutboundWebhookPublicationStatus.DeadLettered,
                applicationReference,
                null,
                applicationReference is null ? "svix_application_missing" : "publication_payload_missing",
                cancellationToken);
            return true;
        }

        var request = new SvixPublishRequest(
            applicationReference,
            publication.EventId,
            publication.EventType,
            payload,
            publication.IdempotencyKey,
            Retention);

        if (attempt.ReconcileFirst)
        {
            DateTimeOffset reconcileUntil = publication.ReconcileUntil
                ?? throw new InvalidOperationException(
                    "A marked webhook publication is missing its reconciliation deadline.");
            if (clock.UtcNow >= reconcileUntil)
            {
                await CompleteAsync(
                    publication,
                    claimOwner,
                    attempt.ClaimedAt,
                    OutboundWebhookPublicationStatus.DeadLettered,
                    applicationReference,
                    null,
                    "svix_reconciliation_expired",
                    cancellationToken);
                return true;
            }

            SvixReconciliationResult reconciliation = await ReconcileAsync(
                publication,
                new(applicationReference, publication.EventId),
                cancellationToken);
            var decision = SvixAmbiguousAcceptanceContract.Decide(
                request,
                reconciliation.Outcome,
                clock.UtcNow,
                reconcileUntil);
            if (decision.Action == SvixAmbiguousReconciliationAction.MarkPublished)
            {
                await CompleteAsync(
                    publication,
                    claimOwner,
                    attempt.ClaimedAt,
                    OutboundWebhookPublicationStatus.Published,
                    applicationReference,
                    reconciliation.MessageReference,
                    null,
                    cancellationToken);
                return true;
            }

            if (decision.Action == SvixAmbiguousReconciliationAction.DeadLetter)
            {
                await CompleteAsync(
                    publication,
                    claimOwner,
                    attempt.ClaimedAt,
                    OutboundWebhookPublicationStatus.DeadLettered,
                    applicationReference,
                    null,
                    reconciliation.FailureCode ?? "svix_reconciliation_expired",
                    cancellationToken);
                return true;
            }

            if (decision.Action == SvixAmbiguousReconciliationAction.RetryLookup)
            {
                await MarkAmbiguousAsync(
                    publication,
                    claimOwner,
                    attempt.ClaimedAt,
                    applicationReference,
                    reconciliation.FailureCode ?? "svix_reconciliation_unavailable",
                    cancellationToken);
                return true;
            }
        }

        SvixPublishResult result = await PublishAsync(publication, request, cancellationToken);
        await ApplyPublishResultAsync(
            publication,
            applicationReference,
            claimOwner,
            attempt.ClaimedAt,
            result,
            cancellationToken);
        return true;
    }

    private Task ApplyPublishResultAsync(
        OutboundWebhookPublication publication,
        string applicationReference,
        string claimOwner,
        DateTimeOffset claimedAt,
        SvixPublishResult result,
        CancellationToken cancellationToken) => result.Outcome switch
        {
            SvixPublishOutcome.Created when result.MessageReference is not null => CompleteAsync(
                publication,
                claimOwner,
                claimedAt,
                OutboundWebhookPublicationStatus.Published,
                applicationReference,
                result.MessageReference,
                null,
                cancellationToken),
            SvixPublishOutcome.PermanentFailure => CompleteAsync(
                publication,
                claimOwner,
                claimedAt,
                OutboundWebhookPublicationStatus.DeadLettered,
                applicationReference,
                null,
                result.FailureCode ?? "svix_publish_rejected",
                cancellationToken),
            SvixPublishOutcome.Created
                or SvixPublishOutcome.Ambiguous
                or SvixPublishOutcome.AlreadyCreated => MarkAmbiguousAsync(
                publication,
                claimOwner,
                claimedAt,
                applicationReference,
                result.FailureCode ?? (result.Outcome == SvixPublishOutcome.Created
                    ? "svix_response_invalid"
                    : "svix_acceptance_ambiguous"),
                cancellationToken),
            _ => ScheduleRetryAsync(
                publication,
                claimOwner,
                claimedAt,
                result.FailureCode ?? "svix_unavailable",
                RetryDelay(publication.AttemptCount),
                cancellationToken)
        };

    private async Task ScheduleRetryAsync(
        OutboundWebhookPublication publication,
        string claimOwner,
        DateTimeOffset claimedAt,
        string failureCode,
        TimeSpan delay,
        CancellationToken cancellationToken)
    {
        if (publication.AttemptCount >= MaximumAttempts)
        {
            await CompleteAsync(
                publication,
                claimOwner,
                claimedAt,
                OutboundWebhookPublicationStatus.DeadLettered,
                publication.ProviderApplicationReference,
                null,
                "svix_attempts_exhausted",
                cancellationToken);
            return;
        }

        var publicationId = publication.Id;
        OutboundWebhookPublicationStatus status = await unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                var current = await publications.GetByIdAsync(publicationId, token)
                    ?? throw new InvalidOperationException("Claimed webhook publication was not found.");
                EnsureClaimGeneration(current, claimOwner, claimedAt);
                current.MarkRetryableFailure(
                    claimOwner,
                    failureCode,
                    clock.UtcNow,
                    clock.UtcNow.Add(delay));
                await AppendAuditAsync(current, AuditOutcome.Failed, token);
                return current.Status;
            },
            cancellationToken);
        RecordTransition(publication, OutboundWebhookPublicationStatus.Claimed, status);
    }

    private async Task MarkAmbiguousAsync(
        OutboundWebhookPublication publication,
        string claimOwner,
        DateTimeOffset claimedAt,
        string applicationReference,
        string failureCode,
        CancellationToken cancellationToken)
    {
        var publicationId = publication.Id;
        OutboundWebhookPublicationStatus status = await unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                var current = await publications.GetByIdAsync(publicationId, token)
                    ?? throw new InvalidOperationException("Claimed webhook publication was not found.");
                EnsureClaimGeneration(current, claimOwner, claimedAt);
                var now = clock.UtcNow;
                DateTimeOffset reconcileUntil = current.ReconcileUntil
                    ?? SvixAmbiguousAcceptanceContract.GetReconcileUntil(now);
                if (now >= reconcileUntil)
                {
                    current.MarkDeadLettered(
                        claimOwner,
                        "svix_reconciliation_expired",
                        now);
                }
                else
                {
                    DateTimeOffset nextReconcileAt = now.Add(ReconciliationDelay);
                    current.MarkAmbiguous(
                        claimOwner,
                        applicationReference,
                        failureCode,
                        now,
                        nextReconcileAt < reconcileUntil ? nextReconcileAt : reconcileUntil,
                        reconcileUntil);
                }
                await AppendAuditAsync(current, AuditOutcome.Failed, token);
                return current.Status;
            },
            cancellationToken);
        RecordTransition(publication, OutboundWebhookPublicationStatus.Claimed, status);
        if (status == OutboundWebhookPublicationStatus.DeadLettered)
        {
            RecordTerminal(publication, status);
        }
    }

    private async Task CompleteAsync(
        OutboundWebhookPublication publication,
        string claimOwner,
        DateTimeOffset claimedAt,
        OutboundWebhookPublicationStatus status,
        string? applicationReference,
        string? messageReference,
        string? failureCode,
        CancellationToken cancellationToken)
    {
        var publicationId = publication.Id;
        OutboundWebhookPublicationStatus completedStatus = await unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                var current = await publications.GetByIdAsync(publicationId, token)
                    ?? throw new InvalidOperationException("Claimed webhook publication was not found.");
                EnsureClaimGeneration(current, claimOwner, claimedAt);
                if (status == OutboundWebhookPublicationStatus.Published
                    && applicationReference is not null
                    && messageReference is not null)
                {
                    current.MarkPublished(claimOwner, applicationReference, messageReference, clock.UtcNow);
                    await AppendAuditAsync(current, AuditOutcome.Succeeded, token);
                    return current.Status;
                }

                current.MarkDeadLettered(
                    claimOwner,
                    failureCode ?? "svix_publication_failed",
                    clock.UtcNow);
                await AppendAuditAsync(current, AuditOutcome.Failed, token);
                return current.Status;
            },
            cancellationToken);
        RecordTransition(publication, OutboundWebhookPublicationStatus.Claimed, completedStatus);
        RecordTerminal(publication, completedStatus);
    }

    private static void EnsureClaimGeneration(
        OutboundWebhookPublication publication,
        string claimOwner,
        DateTimeOffset claimedAt)
    {
        if (publication.Status != OutboundWebhookPublicationStatus.Claimed
            || !string.Equals(publication.ClaimOwner, claimOwner, StringComparison.Ordinal)
            || publication.ClaimedAt != claimedAt)
        {
            throw new InvalidOperationException("The publication claim was reclaimed by another worker.");
        }
    }

    private async Task AppendAuditAsync(
        OutboundWebhookPublication publication,
        AuditOutcome outcome,
        CancellationToken cancellationToken)
    {
        using var activity = ControlPlaneTelemetry.StartWebhookActivity(
            "webhook.audit",
            publication.CorrelationId,
            publication.EventId,
            publication.EventType);
        await auditWriter.AppendAsync(AuditEntry.Create(
            uuidGenerator.New(),
            AuditActorKind.Service,
            "webhook-publication-worker",
            $"outbound-webhook.{publication.Status.ToString().ToLowerInvariant()}",
            "outbound-webhook-publication",
            publication.Id.ToString("D"),
            outcome,
            publication.CorrelationId,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["eventId"] = publication.EventId.ToString("D"),
                ["eventType"] = publication.EventType,
                ["status"] = publication.Status.ToString(),
                ["attemptCount"] = publication.AttemptCount.ToString()
            },
            clock.UtcNow),
            cancellationToken);
    }

    private async Task AppendPayloadPurgeAuditAsync(
        OutboundWebhookPublication publication,
        CancellationToken cancellationToken)
    {
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["eventId"] = publication.EventId.ToString("D"),
            ["eventType"] = publication.EventType,
            ["status"] = publication.Status.ToString(),
            ["payloadHash"] = publication.PayloadHash,
            ["payloadLength"] = publication.PayloadLength.ToString()
        };
        if (publication.CustomerAccountId is { } customerAccountId)
        {
            metadata["customerAccountId"] = customerAccountId.ToString("D");
        }

        using var activity = ControlPlaneTelemetry.StartWebhookActivity(
            "webhook.audit",
            publication.CorrelationId,
            publication.EventId,
            publication.EventType);
        await auditWriter.AppendAsync(AuditEntry.Create(
            uuidGenerator.New(),
            AuditActorKind.Service,
            "webhook-publication-worker",
            "outbound-webhook.payload-purged",
            "outbound-webhook-publication",
            publication.Id.ToString("D"),
            AuditOutcome.Succeeded,
            publication.CorrelationId,
            metadata,
            clock.UtcNow), cancellationToken);
    }

    private async Task<SvixPublishResult> PublishAsync(
        OutboundWebhookPublication publication,
        SvixPublishRequest request,
        CancellationToken cancellationToken)
    {
        var startedAt = Stopwatch.GetTimestamp();
        using var activity = ControlPlaneTelemetry.StartWebhookActivity(
            "webhook.svix.publish",
            publication.CorrelationId,
            publication.EventId,
            publication.EventType);
        try
        {
            SvixPublishResult result = await publisher.PublishAsync(request, cancellationToken);
            activity?.SetTag("outcome", result.Outcome.ToString().ToLowerInvariant());
            activity?.SetStatus(result.Outcome == SvixPublishOutcome.Created
                ? ActivityStatusCode.Ok
                : ActivityStatusCode.Error);
            ControlPlaneTelemetry.RecordWebhookPublish(
                result.Outcome,
                Stopwatch.GetElapsedTime(startedAt));
            return result;
        }
        catch
        {
            activity?.SetTag("outcome", "failed");
            activity?.SetStatus(ActivityStatusCode.Error);
            ControlPlaneTelemetry.RecordWebhookPublishFailure(Stopwatch.GetElapsedTime(startedAt));
            throw;
        }
    }

    private async Task<SvixReconciliationResult> ReconcileAsync(
        OutboundWebhookPublication publication,
        SvixReconcileRequest request,
        CancellationToken cancellationToken)
    {
        var startedAt = Stopwatch.GetTimestamp();
        using var activity = ControlPlaneTelemetry.StartWebhookActivity(
            "webhook.svix.reconcile",
            publication.CorrelationId,
            publication.EventId,
            publication.EventType);
        try
        {
            SvixReconciliationResult result = await publisher.ReconcileAsync(request, cancellationToken);
            activity?.SetTag("outcome", result.Outcome.ToString().ToLowerInvariant());
            activity?.SetStatus(result.Outcome is SvixReconciliationOutcome.Found
                or SvixReconciliationOutcome.NotFound
                    ? ActivityStatusCode.Ok
                    : ActivityStatusCode.Error);
            ControlPlaneTelemetry.RecordWebhookReconcile(
                result.Outcome,
                Stopwatch.GetElapsedTime(startedAt));
            return result;
        }
        catch
        {
            activity?.SetTag("outcome", "failed");
            activity?.SetStatus(ActivityStatusCode.Error);
            ControlPlaneTelemetry.RecordWebhookReconcileFailure(Stopwatch.GetElapsedTime(startedAt));
            throw;
        }
    }

    private void RecordTransition(
        OutboundWebhookPublication publication,
        OutboundWebhookPublicationStatus from,
        OutboundWebhookPublicationStatus to)
    {
        using var activity = ControlPlaneTelemetry.StartWebhookActivity(
            "webhook.transition",
            publication.CorrelationId,
            publication.EventId,
            publication.EventType);
        activity?.SetTag("from", from.ToString().ToLowerInvariant());
        activity?.SetTag("to", to.ToString().ToLowerInvariant());
        ControlPlaneTelemetry.RecordWebhookTransition(from, to);
        if (to == OutboundWebhookPublicationStatus.DeadLettered)
        {
            ControlPlaneTelemetry.RecordWebhookDeadLetter();
        }
    }

    private void RecordTerminal(
        OutboundWebhookPublication publication,
        OutboundWebhookPublicationStatus status) =>
        ControlPlaneTelemetry.RecordWebhookTerminalLatency(
            status,
            clock.UtcNow - publication.CreatedAt);

    private static TimeSpan RetryDelay(int attemptCount) => TimeSpan.FromSeconds(
        Math.Min(
            MaximumRetrySeconds,
            InitialRetrySeconds * Math.Pow(2, Math.Max(0, attemptCount - 1))));
}
