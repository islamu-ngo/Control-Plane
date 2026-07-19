// ABOUTME: Claims durable webhook publications and records Svix publication or reconciliation evidence.
// ABOUTME: Keeps provider calls outside short database transactions and recovers expired claims safely.

using Event.ControlPlane.Application.Abstractions;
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
    public static readonly TimeSpan ClaimLease = TimeSpan.FromMinutes(1);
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
        var due = await publications.ListDueAsync(dueAt, maximumCount, cancellationToken);
        var ambiguous = await publications.ListAmbiguousDueAsync(dueAt, maximumCount, cancellationToken);
        var ids = due.Concat(ambiguous).Select(item => item.Id).Distinct().Take(maximumCount).ToArray();
        var processed = 0;
        foreach (Guid id in ids)
        {
            if (await ProcessOneAsync(id, claimOwner, cancellationToken))
            {
                processed++;
            }
        }

        return processed;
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
            SvixReconciliationResult reconciliation = await publisher.ReconcileAsync(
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
                await ScheduleRetryAsync(
                    publication,
                    claimOwner,
                    attempt.ClaimedAt,
                    reconciliation.FailureCode ?? "svix_reconciliation_unavailable",
                    ReconciliationDelay,
                    cancellationToken);
                return true;
            }
        }

        SvixPublishResult result = await publisher.PublishAsync(request, cancellationToken);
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
        await unitOfWork.ExecuteInTransactionAsync(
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
            },
            cancellationToken);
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
        await unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                var current = await publications.GetByIdAsync(publicationId, token)
                    ?? throw new InvalidOperationException("Claimed webhook publication was not found.");
                EnsureClaimGeneration(current, claimOwner, claimedAt);
                var now = clock.UtcNow;
                current.MarkAmbiguous(
                    claimOwner,
                    applicationReference,
                    failureCode,
                    now,
                    now.Add(ReconciliationDelay),
                    current.ReconcileUntil ?? SvixAmbiguousAcceptanceContract.GetReconcileUntil(now));
                await AppendAuditAsync(current, AuditOutcome.Failed, token);
            },
            cancellationToken);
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
        await unitOfWork.ExecuteInTransactionAsync(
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
                    return;
                }

                current.MarkDeadLettered(
                    claimOwner,
                    failureCode ?? "svix_publication_failed",
                    clock.UtcNow);
                await AppendAuditAsync(current, AuditOutcome.Failed, token);
            },
            cancellationToken);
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

    private Task AppendAuditAsync(
        OutboundWebhookPublication publication,
        AuditOutcome outcome,
        CancellationToken cancellationToken) => auditWriter.AppendAsync(
        AuditEntry.Create(
            uuidGenerator.New(),
            AuditActorKind.Service,
            "webhook-publication-worker",
            $"outbound-webhook.{publication.Status.ToString().ToLowerInvariant()}",
            "outbound-webhook-publication",
            publication.Id.ToString("D"),
            outcome,
            publication.IdempotencyKey,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["eventId"] = publication.EventId.ToString("D"),
                ["eventType"] = publication.EventType,
                ["status"] = publication.Status.ToString(),
                ["attemptCount"] = publication.AttemptCount.ToString()
            },
            clock.UtcNow),
        cancellationToken);

    private static TimeSpan RetryDelay(int attemptCount) => TimeSpan.FromSeconds(
        Math.Min(
            MaximumRetrySeconds,
            InitialRetrySeconds * Math.Pow(2, Math.Max(0, attemptCount - 1))));
}
