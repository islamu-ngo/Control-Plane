// ABOUTME: Models durable outbound webhook publication identity, claims, ambiguity, and terminal evidence.
// ABOUTME: Stores only bounded business fingerprints and opaque provider references without transport secrets.

using System.Diagnostics;
using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Webhooks;

public enum OutboundWebhookPublicationStatus
{
    Pending,
    Claimed,
    RetryScheduled,
    Ambiguous,
    Published,
    DeadLettered
}

public sealed class OutboundWebhookPublication
{
    public const int MaximumPayloadLength = 65_536;
    public const int MaximumClaimOwnerLength = 200;
    public const int MaximumFailureCodeLength = 100;
    public const int MaximumProviderReferenceLength = 200;
    public const int MaximumResolutionReasonLength = 500;
    public const int MaximumCorrelationIdLength = 200;
    public const int MaximumTraceParentLength = 55;

    private OutboundWebhookPublication()
    {
        OwnerType = null!;
        IdempotencyKey = null!;
        EventType = null!;
        PayloadHash = null!;
        CorrelationId = null!;
    }

    private OutboundWebhookPublication(
        Guid eventId,
        Guid partnerAccountId,
        Guid? customerAccountId,
        string ownerType,
        Guid ownerId,
        string idempotencyKey,
        string eventType,
        int schemaVersion,
        string payloadHash,
        int payloadLength,
        string correlationId,
        string? traceParent,
        DateTimeOffset occurredAt)
    {
        Id = DomainIdentity.RequireVersion7(eventId, nameof(eventId));
        PartnerAccountId = DomainIdentity.RequireVersion7(
            partnerAccountId,
            nameof(partnerAccountId));
        CustomerAccountId = customerAccountId is null
            ? null
            : DomainIdentity.RequireVersion7(customerAccountId.Value, nameof(customerAccountId));
        OwnerType = DomainGuard.Required(ownerType, 100, nameof(ownerType));
        OwnerId = DomainIdentity.RequireVersion7(ownerId, nameof(ownerId));
        IdempotencyKey = DomainGuard.Required(idempotencyKey, 200, nameof(idempotencyKey));
        EventType = DomainGuard.Required(eventType, 100, nameof(eventType));
        if (schemaVersion <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(schemaVersion));
        }

        SchemaVersion = schemaVersion;
        PayloadHash = DomainGuard.Sha256(payloadHash, nameof(payloadHash));
        if (payloadLength <= 0 || payloadLength > MaximumPayloadLength)
        {
            throw new ArgumentOutOfRangeException(nameof(payloadLength));
        }

        PayloadLength = payloadLength;
        CorrelationId = DomainGuard.Required(
            correlationId,
            MaximumCorrelationIdLength,
            nameof(correlationId));
        TraceParent = NormalizeTraceParent(traceParent);
        OccurredAt = UtcTime.Require(occurredAt, nameof(occurredAt));
        CreatedAt = OccurredAt;
        Status = OutboundWebhookPublicationStatus.Pending;
    }

    public Guid Id { get; }
    public Guid EventId => Id;
    public Guid PartnerAccountId { get; }
    public Guid? CustomerAccountId { get; }
    public string OwnerType { get; }
    public Guid OwnerId { get; }
    public string IdempotencyKey { get; }
    public string EventType { get; }
    public int SchemaVersion { get; }
    public string PayloadHash { get; }
    public int PayloadLength { get; }
    public string CorrelationId { get; }
    public string? TraceParent { get; }
    public OutboundWebhookPublicationStatus Status { get; private set; }
    public int AttemptCount { get; private set; }
    public string? ClaimOwner { get; private set; }
    public DateTimeOffset? ClaimedAt { get; private set; }
    public DateTimeOffset? ClaimExpiresAt { get; private set; }
    public DateTimeOffset OccurredAt { get; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset? LastAttemptAt { get; private set; }
    public DateTimeOffset? NextAttemptAt { get; private set; }
    public DateTimeOffset? AmbiguousSinceAt { get; private set; }
    public DateTimeOffset? ReconcileUntil { get; private set; }
    public string? ProviderApplicationReference { get; private set; }
    public string? ProviderMessageReference { get; private set; }
    public string? FailureCode { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }
    public DateTimeOffset? DeadLetteredAt { get; private set; }
    public Guid? ResolvedByOperatorAccountId { get; private set; }
    public string? ResolutionReason { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }
    public DateTimeOffset? PayloadPurgedAt { get; private set; }

    public static OutboundWebhookPublication Create(
        Guid eventId,
        Guid partnerAccountId,
        Guid? customerAccountId,
        string ownerType,
        Guid ownerId,
        string idempotencyKey,
        string eventType,
        int schemaVersion,
        string payloadHash,
        int payloadLength,
        string correlationId,
        string? traceParent,
        DateTimeOffset occurredAt) =>
        new(
            eventId,
            partnerAccountId,
            customerAccountId,
            ownerType,
            ownerId,
            idempotencyKey,
            eventType,
            schemaVersion,
            payloadHash,
            payloadLength,
            correlationId,
            traceParent,
            occurredAt);

    public bool TryClaim(
        string claimOwner,
        DateTimeOffset claimedAt,
        TimeSpan leaseDuration)
    {
        var owner = DomainGuard.Required(
            claimOwner,
            MaximumClaimOwnerLength,
            nameof(claimOwner));
        UtcTime.RequireNotBefore(claimedAt, LastAttemptAt ?? CreatedAt, nameof(claimedAt));
        if (leaseDuration <= TimeSpan.Zero || leaseDuration > TimeSpan.FromMinutes(10))
        {
            throw new ArgumentOutOfRangeException(nameof(leaseDuration));
        }

        var canClaim = Status == OutboundWebhookPublicationStatus.Pending
            || Status == OutboundWebhookPublicationStatus.RetryScheduled
                && NextAttemptAt <= claimedAt
            || Status == OutboundWebhookPublicationStatus.Ambiguous
                && NextAttemptAt <= claimedAt
            || Status == OutboundWebhookPublicationStatus.Claimed
                && ClaimExpiresAt <= claimedAt;
        if (!canClaim)
        {
            return false;
        }

        Status = OutboundWebhookPublicationStatus.Claimed;
        ClaimOwner = owner;
        ClaimedAt = claimedAt;
        ClaimExpiresAt = claimedAt.Add(leaseDuration);
        return true;
    }

    public void BeginAttempt(string claimOwner, DateTimeOffset attemptedAt)
    {
        EnsureClaimOwner(claimOwner, attemptedAt);
        if (LastAttemptAt >= ClaimedAt)
        {
            throw new InvalidOperationException("The publication claim already started an attempt.");
        }

        LastAttemptAt = attemptedAt;
        AttemptCount = checked(AttemptCount + 1);
    }

    public void MarkPublishAcceptancePending(
        string claimOwner,
        string providerApplicationReference,
        DateTimeOffset markedAt,
        DateTimeOffset reconcileUntil)
    {
        EnsureAttemptOwner(claimOwner, markedAt);
        UtcTime.RequireNotBefore(reconcileUntil, markedAt, nameof(reconcileUntil));
        if (reconcileUntil == markedAt)
        {
            throw new ArgumentOutOfRangeException(nameof(reconcileUntil));
        }

        SetApplicationReference(providerApplicationReference);
        AmbiguousSinceAt ??= markedAt;
        ReconcileUntil ??= reconcileUntil;
        if (ReconcileUntil != reconcileUntil)
        {
            throw new InvalidOperationException("The publication reconciliation deadline is immutable.");
        }
    }

    public void MarkRetryableFailure(
        string claimOwner,
        string failureCode,
        DateTimeOffset failedAt,
        DateTimeOffset retryAt)
    {
        EnsureAttemptOwner(claimOwner, failedAt);
        UtcTime.RequireNotBefore(retryAt, failedAt, nameof(retryAt));
        if (retryAt == failedAt)
        {
            throw new ArgumentOutOfRangeException(nameof(retryAt));
        }

        FailureCode = DomainGuard.Required(
            failureCode,
            MaximumFailureCodeLength,
            nameof(failureCode));
        Status = OutboundWebhookPublicationStatus.RetryScheduled;
        NextAttemptAt = retryAt;
        AmbiguousSinceAt = null;
        ReconcileUntil = null;
        ClearClaim();
    }

    public void MarkAmbiguous(
        string claimOwner,
        string providerApplicationReference,
        string failureCode,
        DateTimeOffset ambiguousAt,
        DateTimeOffset nextReconcileAt,
        DateTimeOffset reconcileUntil)
    {
        EnsureAttemptOwner(claimOwner, ambiguousAt);
        UtcTime.RequireNotBefore(nextReconcileAt, ambiguousAt, nameof(nextReconcileAt));
        UtcTime.RequireNotBefore(reconcileUntil, nextReconcileAt, nameof(reconcileUntil));
        if (nextReconcileAt == ambiguousAt)
        {
            throw new ArgumentOutOfRangeException(nameof(nextReconcileAt));
        }

        SetApplicationReference(providerApplicationReference);
        FailureCode = DomainGuard.Required(
            failureCode,
            MaximumFailureCodeLength,
            nameof(failureCode));
        AmbiguousSinceAt ??= ambiguousAt;
        ReconcileUntil ??= reconcileUntil;
        if (ReconcileUntil != reconcileUntil)
        {
            throw new InvalidOperationException("The publication reconciliation deadline is immutable.");
        }

        Status = OutboundWebhookPublicationStatus.Ambiguous;
        NextAttemptAt = nextReconcileAt;
        ClearClaim();
    }

    public void MarkPublished(
        string claimOwner,
        string providerApplicationReference,
        string providerMessageReference,
        DateTimeOffset publishedAt)
    {
        var applicationReference = ProviderReference(
            providerApplicationReference,
            nameof(providerApplicationReference));
        var messageReference = ProviderReference(
            providerMessageReference,
            nameof(providerMessageReference));
        if (Status == OutboundWebhookPublicationStatus.Published)
        {
            if (!string.Equals(
                    ProviderApplicationReference,
                    applicationReference,
                    StringComparison.Ordinal)
                || !string.Equals(
                    ProviderMessageReference,
                    messageReference,
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Published provider evidence is immutable.");
            }

            return;
        }

        EnsureAttemptOwner(claimOwner, publishedAt);
        SetApplicationReference(applicationReference);
        ProviderMessageReference = messageReference;
        Status = OutboundWebhookPublicationStatus.Published;
        FailureCode = null;
        NextAttemptAt = null;
        PublishedAt = publishedAt;
        ClearClaim();
    }

    public void MarkDeadLettered(
        string claimOwner,
        string failureCode,
        DateTimeOffset deadLetteredAt)
    {
        var evidence = DomainGuard.Required(
            failureCode,
            MaximumFailureCodeLength,
            nameof(failureCode));
        if (Status == OutboundWebhookPublicationStatus.DeadLettered)
        {
            if (!string.Equals(FailureCode, evidence, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Dead-letter evidence is immutable.");
            }

            return;
        }

        EnsureAttemptOwner(claimOwner, deadLetteredAt);
        Status = OutboundWebhookPublicationStatus.DeadLettered;
        FailureCode = evidence;
        NextAttemptAt = null;
        DeadLetteredAt = deadLetteredAt;
        ClearClaim();
    }

    public void RequestOperatorRetry(
        DateTimeOffset requestedAt,
        DateTimeOffset reconcileUntil)
    {
        UtcTime.RequireNotBefore(requestedAt, DeadLetteredAt ?? CreatedAt, nameof(requestedAt));
        UtcTime.RequireNotBefore(reconcileUntil, requestedAt, nameof(reconcileUntil));
        if (reconcileUntil == requestedAt)
        {
            throw new ArgumentOutOfRangeException(nameof(reconcileUntil));
        }

        if (Status != OutboundWebhookPublicationStatus.DeadLettered
            || ResolvedAt is not null
            || PayloadPurgedAt is not null
            || ProviderApplicationReference is null)
        {
            throw new InvalidOperationException(
                "Only an unresolved dead-letter publication with retained payload identity can be retried.");
        }

        Status = OutboundWebhookPublicationStatus.Ambiguous;
        AmbiguousSinceAt = requestedAt;
        ReconcileUntil = reconcileUntil;
        NextAttemptAt = requestedAt;
        ClearClaim();
    }

    public void Resolve(
        Guid operatorAccountId,
        string reason,
        DateTimeOffset resolvedAt)
    {
        var actorId = DomainIdentity.RequireVersion7(operatorAccountId, nameof(operatorAccountId));
        var boundedReason = DomainGuard.Required(
            reason,
            MaximumResolutionReasonLength,
            nameof(reason));
        UtcTime.RequireNotBefore(resolvedAt, DeadLetteredAt ?? CreatedAt, nameof(resolvedAt));
        if (Status != OutboundWebhookPublicationStatus.DeadLettered || ResolvedAt is not null)
        {
            throw new InvalidOperationException("Only an unresolved dead-letter publication can be resolved.");
        }

        ResolvedByOperatorAccountId = actorId;
        ResolutionReason = boundedReason;
        ResolvedAt = resolvedAt;
    }

    public bool TryMarkPayloadPurged(DateTimeOffset purgedAt, TimeSpan retention)
    {
        UtcTime.Require(purgedAt, nameof(purgedAt));
        if (retention <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(retention));
        }

        if (PayloadPurgedAt is not null)
        {
            return false;
        }

        DateTimeOffset? terminalAt = Status switch
        {
            OutboundWebhookPublicationStatus.Published => PublishedAt,
            OutboundWebhookPublicationStatus.DeadLettered when ResolvedAt is not null => ResolvedAt,
            _ => null
        };
        if (terminalAt is null || terminalAt.Value.Add(retention) > purgedAt)
        {
            return false;
        }

        PayloadPurgedAt = purgedAt;
        return true;
    }

    private void EnsureClaimOwner(string claimOwner, DateTimeOffset changedAt)
    {
        UtcTime.RequireNotBefore(changedAt, ClaimedAt ?? CreatedAt, nameof(changedAt));
        if (Status != OutboundWebhookPublicationStatus.Claimed
            || !string.Equals(ClaimOwner, claimOwner, StringComparison.Ordinal)
            || ClaimExpiresAt < changedAt)
        {
            throw new InvalidOperationException("The publication claim is not owned by this worker.");
        }
    }

    private void EnsureAttemptOwner(string claimOwner, DateTimeOffset changedAt)
    {
        EnsureClaimOwner(claimOwner, changedAt);
        if (LastAttemptAt is null || LastAttemptAt < ClaimedAt)
        {
            throw new InvalidOperationException("The publication attempt has not started.");
        }
    }

    private void SetApplicationReference(string providerApplicationReference)
    {
        var reference = ProviderReference(
            providerApplicationReference,
            nameof(providerApplicationReference));
        if (ProviderApplicationReference is not null
            && !string.Equals(ProviderApplicationReference, reference, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The provider application reference is immutable.");
        }

        ProviderApplicationReference = reference;
    }

    private static string ProviderReference(string value, string parameterName) =>
        DomainGuard.Required(value, MaximumProviderReferenceLength, parameterName);

    private static string? NormalizeTraceParent(string? traceParent)
    {
        if (traceParent is null)
        {
            return null;
        }

        if (traceParent.Length > MaximumTraceParentLength
            || !traceParent.StartsWith("00-", StringComparison.Ordinal)
            || !ActivityContext.TryParse(traceParent, null, true, out _))
        {
            throw new ArgumentException("A valid W3C trace parent is required.", nameof(traceParent));
        }

        return traceParent;
    }

    private void ClearClaim()
    {
        ClaimOwner = null;
        ClaimedAt = null;
        ClaimExpiresAt = null;
    }
}
