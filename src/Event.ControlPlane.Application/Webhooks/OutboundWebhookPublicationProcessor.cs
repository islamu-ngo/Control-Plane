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
        await unitOfWork.ExecuteInTransactionAsync(
            _ =>
            {
                publication.BeginAttempt(claimOwner, clock.UtcNow);
                return Task.CompletedTask;
            },
            cancellationToken);

        if (application is null || payload is null)
        {
            await CompleteAsync(
                publication,
                claimOwner,
                OutboundWebhookPublicationStatus.DeadLettered,
                application?.ProviderApplicationReference,
                null,
                application is null ? "svix_application_missing" : "publication_payload_missing",
                cancellationToken);
            return true;
        }

        var request = new SvixPublishRequest(
            application.ProviderApplicationReference,
            publication.EventId,
            publication.EventType,
            payload,
            publication.IdempotencyKey,
            Retention);

        if (publication.AmbiguousSinceAt is not null && publication.ReconcileUntil is { } reconcileUntil)
        {
            SvixReconciliationResult reconciliation = await publisher.ReconcileAsync(
                new(application.ProviderApplicationReference, publication.EventId),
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
                    OutboundWebhookPublicationStatus.Published,
                    application.ProviderApplicationReference,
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
                    OutboundWebhookPublicationStatus.DeadLettered,
                    application.ProviderApplicationReference,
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
                    reconciliation.FailureCode ?? "svix_reconciliation_unavailable",
                    ReconciliationDelay,
                    cancellationToken);
                return true;
            }
        }

        SvixPublishResult result = await publisher.PublishAsync(request, cancellationToken);
        await ApplyPublishResultAsync(
            publication,
            application.ProviderApplicationReference,
            claimOwner,
            result,
            cancellationToken);
        return true;
    }

    private Task ApplyPublishResultAsync(
        OutboundWebhookPublication publication,
        string applicationReference,
        string claimOwner,
        SvixPublishResult result,
        CancellationToken cancellationToken) => result.Outcome switch
        {
            SvixPublishOutcome.Created when result.MessageReference is not null => CompleteAsync(
                publication,
                claimOwner,
                OutboundWebhookPublicationStatus.Published,
                applicationReference,
                result.MessageReference,
                null,
                cancellationToken),
            SvixPublishOutcome.PermanentFailure => CompleteAsync(
                publication,
                claimOwner,
                OutboundWebhookPublicationStatus.DeadLettered,
                applicationReference,
                null,
                result.FailureCode ?? "svix_publish_rejected",
                cancellationToken),
            SvixPublishOutcome.Ambiguous or SvixPublishOutcome.AlreadyCreated => MarkAmbiguousAsync(
                publication,
                claimOwner,
                applicationReference,
                result.FailureCode ?? "svix_acceptance_ambiguous",
                cancellationToken),
            _ => ScheduleRetryAsync(
                publication,
                claimOwner,
                result.FailureCode ?? "svix_unavailable",
                RetryDelay(publication.AttemptCount),
                cancellationToken)
        };

    private Task ScheduleRetryAsync(
        OutboundWebhookPublication publication,
        string claimOwner,
        string failureCode,
        TimeSpan delay,
        CancellationToken cancellationToken) => publication.AttemptCount >= MaximumAttempts
            ? CompleteAsync(
                publication,
                claimOwner,
                OutboundWebhookPublicationStatus.DeadLettered,
                publication.ProviderApplicationReference,
                null,
                "svix_attempts_exhausted",
                cancellationToken)
            : unitOfWork.ExecuteInTransactionAsync(
                async token =>
                {
                    publication.MarkRetryableFailure(
                        claimOwner,
                        failureCode,
                        clock.UtcNow,
                        clock.UtcNow.Add(delay));
                    await AppendAuditAsync(publication, AuditOutcome.Failed, token);
                },
                cancellationToken);

    private Task MarkAmbiguousAsync(
        OutboundWebhookPublication publication,
        string claimOwner,
        string applicationReference,
        string failureCode,
        CancellationToken cancellationToken) => unitOfWork.ExecuteInTransactionAsync(
        async token =>
        {
            var now = clock.UtcNow;
            publication.MarkAmbiguous(
                claimOwner,
                applicationReference,
                failureCode,
                now,
                now.Add(ReconciliationDelay),
                SvixAmbiguousAcceptanceContract.GetReconcileUntil(now));
            await AppendAuditAsync(publication, AuditOutcome.Failed, token);
        },
        cancellationToken);

    private Task CompleteAsync(
        OutboundWebhookPublication publication,
        string claimOwner,
        OutboundWebhookPublicationStatus status,
        string? applicationReference,
        string? messageReference,
        string? failureCode,
        CancellationToken cancellationToken) => unitOfWork.ExecuteInTransactionAsync(
        async token =>
        {
            if (status == OutboundWebhookPublicationStatus.Published
                && applicationReference is not null
                && messageReference is not null)
            {
                publication.MarkPublished(claimOwner, applicationReference, messageReference, clock.UtcNow);
                await AppendAuditAsync(publication, AuditOutcome.Succeeded, token);
                return;
            }

            publication.MarkDeadLettered(
                claimOwner,
                failureCode ?? "svix_publication_failed",
                clock.UtcNow);
            await AppendAuditAsync(publication, AuditOutcome.Failed, token);
        },
        cancellationToken);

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
