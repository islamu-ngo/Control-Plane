// ABOUTME: Models transactional outbox delivery and idempotent write-result replay state.
// ABOUTME: Bounds serialized results, stores only request hashes, and keeps completed records immutable.

using System.Security.Cryptography;
using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Messaging;

public enum OutboxMessageStatus
{
    Pending,
    Processing,
    Completed,
    Failed,
    DeadLettered
}

public sealed class OutboxMessage
{
    public const int MaximumPayloadLength = 65_536;
    public const int MaximumErrorLength = 2_000;
    public const int MaximumRetryCount = 20;
    public const int MaximumInitialRetryDelaySeconds = 3_600;
    public const int MaximumRetryDelaySeconds = 86_400;

    private OutboxMessage(
        Guid id,
        string aggregateType,
        Guid aggregateId,
        string eventType,
        string? payload,
        int maxRetries,
        DateTimeOffset createdAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        AggregateType = DomainGuard.Required(aggregateType, 200, nameof(aggregateType));
        AggregateId = DomainIdentity.RequireVersion7(aggregateId, nameof(aggregateId));
        EventType = DomainGuard.Required(eventType, 200, nameof(eventType));
        Payload = DomainGuard.Optional(payload, MaximumPayloadLength, nameof(payload));
        if (maxRetries <= 0 || maxRetries > MaximumRetryCount)
        {
            throw new ArgumentOutOfRangeException(nameof(maxRetries));
        }

        MaxRetries = maxRetries;
        CreatedAt = UtcTime.Require(createdAt, nameof(createdAt));
        Status = OutboxMessageStatus.Pending;
    }

    public Guid Id { get; }
    public string AggregateType { get; }
    public Guid AggregateId { get; }
    public string EventType { get; }
    public string? Payload { get; }
    public OutboxMessageStatus Status { get; private set; }
    public int RetryCount { get; private set; }
    public int MaxRetries { get; }
    public string? LastError { get; private set; }
    public string? ClaimOwner { get; private set; }
    public DateTimeOffset? ClaimExpiresAt { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset? NextRetryAt { get; private set; }
    public DateTimeOffset? ProcessedAt { get; private set; }
    public DateTimeOffset? DeadLetteredAt { get; private set; }

    public static OutboxMessage Create(
        Guid id,
        string aggregateType,
        Guid aggregateId,
        string eventType,
        string? payload,
        int maxRetries,
        DateTimeOffset createdAt) =>
        new(id, aggregateType, aggregateId, eventType, payload, maxRetries, createdAt);

    public bool TryMarkAsProcessing(
        string claimOwner,
        DateTimeOffset processingAt,
        TimeSpan leaseDuration)
    {
        var owner = DomainGuard.Required(claimOwner, 200, nameof(claimOwner));
        UtcTime.RequireNotBefore(processingAt, CreatedAt, nameof(processingAt));
        if (leaseDuration <= TimeSpan.Zero || leaseDuration > TimeSpan.FromMinutes(10))
        {
            throw new ArgumentOutOfRangeException(nameof(leaseDuration));
        }

        var canClaim = Status == OutboxMessageStatus.Pending
            || Status == OutboxMessageStatus.Failed && NextRetryAt <= processingAt
            || Status == OutboxMessageStatus.Processing && ClaimExpiresAt <= processingAt;
        if (!canClaim)
        {
            return false;
        }

        Status = OutboxMessageStatus.Processing;
        ClaimOwner = owner;
        ClaimExpiresAt = processingAt.Add(leaseDuration);
        return true;
    }

    public void MarkCompleted(string claimOwner, DateTimeOffset completedAt)
    {
        EnsureProcessing(claimOwner, completedAt);
        Status = OutboxMessageStatus.Completed;
        LastError = null;
        ClaimOwner = null;
        ClaimExpiresAt = null;
        NextRetryAt = null;
        ProcessedAt = completedAt;
    }

    public void MarkFailed(
        string claimOwner,
        string redactedError,
        DateTimeOffset failedAt,
        int initialRetryDelaySeconds,
        int maxRetryDelaySeconds)
    {
        EnsureProcessing(claimOwner, failedAt);
        ValidateRetryDelays(initialRetryDelaySeconds, maxRetryDelaySeconds);

        LastError = DomainGuard.Required(redactedError, MaximumErrorLength, nameof(redactedError));
        var retryDelay = CalculateRetryDelay(
            initialRetryDelaySeconds,
            maxRetryDelaySeconds,
            RetryCount);
        RetryCount = checked(RetryCount + 1);
        ClaimOwner = null;
        ClaimExpiresAt = null;

        if (RetryCount >= MaxRetries)
        {
            Status = OutboxMessageStatus.DeadLettered;
            NextRetryAt = null;
            DeadLetteredAt = failedAt;
            return;
        }

        Status = OutboxMessageStatus.Failed;
        NextRetryAt = failedAt.AddSeconds(retryDelay);
    }

    public void MarkDeadLettered(
        string claimOwner,
        string redactedError,
        DateTimeOffset deadLetteredAt)
    {
        EnsureProcessing(claimOwner, deadLetteredAt);
        LastError = DomainGuard.Required(redactedError, MaximumErrorLength, nameof(redactedError));
        Status = OutboxMessageStatus.DeadLettered;
        ClaimOwner = null;
        ClaimExpiresAt = null;
        NextRetryAt = null;
        DeadLetteredAt = deadLetteredAt;
    }

    private void EnsureProcessing(string claimOwner, DateTimeOffset at)
    {
        UtcTime.RequireNotBefore(at, CreatedAt, nameof(at));
        if (Status != OutboxMessageStatus.Processing
            || !string.Equals(ClaimOwner, claimOwner, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The outbox claim is not owned by this worker.");
        }
    }

    private static void ValidateRetryDelays(int initialRetryDelaySeconds, int maxRetryDelaySeconds)
    {
        if (initialRetryDelaySeconds <= 0
            || initialRetryDelaySeconds > MaximumInitialRetryDelaySeconds)
        {
            throw new ArgumentOutOfRangeException(nameof(initialRetryDelaySeconds));
        }

        if (maxRetryDelaySeconds < initialRetryDelaySeconds
            || maxRetryDelaySeconds > MaximumRetryDelaySeconds)
        {
            throw new ArgumentOutOfRangeException(nameof(maxRetryDelaySeconds));
        }
    }

    private static int CalculateRetryDelay(
        int initialRetryDelaySeconds,
        int maxRetryDelaySeconds,
        int retryCount)
    {
        var delay = initialRetryDelaySeconds;
        for (var retry = 0; retry < retryCount && delay < maxRetryDelaySeconds; retry++)
        {
            delay = Math.Min(delay * 2, maxRetryDelaySeconds);
        }

        return delay;
    }
}

public enum IdempotencyRecordStatus
{
    InProgress,
    Completed,
    Failed
}

public sealed class IdempotencyRecord
{
    public const int RequestHashLength = 32;
    public const int MaximumResultLength = 65_536;

    private byte[] _requestHash;

    private IdempotencyRecord()
    {
        Route = null!;
        ActorId = null!;
        Key = null!;
        _requestHash = [];
    }

    private IdempotencyRecord(
        Guid id,
        string route,
        string actorId,
        string key,
        ReadOnlySpan<byte> requestHash,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        Route = DomainGuard.Required(route, 500, nameof(route));
        ActorId = DomainGuard.Required(actorId, 200, nameof(actorId));
        Key = DomainGuard.Required(key, 200, nameof(key));
        if (requestHash.Length != RequestHashLength)
        {
            throw new ArgumentException("A SHA-256 request hash is required.", nameof(requestHash));
        }

        CreatedAt = UtcTime.Require(createdAt, nameof(createdAt));
        ExpiresAt = UtcTime.Require(expiresAt, nameof(expiresAt));
        if (ExpiresAt <= CreatedAt)
        {
            throw new ArgumentOutOfRangeException(nameof(expiresAt));
        }

        _requestHash = requestHash.ToArray();
        Status = IdempotencyRecordStatus.InProgress;
    }

    public Guid Id { get; }
    public string Route { get; }
    public string ActorId { get; }
    public string Key { get; }
    public byte[] RequestHash => (byte[])_requestHash.Clone();
    public IdempotencyRecordStatus Status { get; private set; }
    public int? ResultStatusCode { get; private set; }
    public string? Result { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset ExpiresAt { get; }
    public DateTimeOffset? CompletedAt { get; private set; }

    public static IdempotencyRecord CreateSha256(
        Guid id,
        string route,
        string actorId,
        string key,
        ReadOnlySpan<byte> requestHash,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt) =>
        new(id, route, actorId, key, requestHash, createdAt, expiresAt);

    public bool MatchesRequestHash(ReadOnlySpan<byte> candidateHash)
    {
        Span<byte> normalizedCandidate = stackalloc byte[RequestHashLength];
        candidateHash[..Math.Min(candidateHash.Length, RequestHashLength)].CopyTo(normalizedCandidate);
        return candidateHash.Length == RequestHashLength
            & CryptographicOperations.FixedTimeEquals(normalizedCandidate, _requestHash);
    }

    public bool CanReplayAt(DateTimeOffset at)
    {
        UtcTime.RequireNotBefore(at, CreatedAt, nameof(at));
        return Status is IdempotencyRecordStatus.Completed or IdempotencyRecordStatus.Failed
            && at < ExpiresAt;
    }

    public void Complete(int statusCode, string? result, DateTimeOffset completedAt) =>
        RecordResult(IdempotencyRecordStatus.Completed, statusCode, result, completedAt);

    public void Fail(int statusCode, string? result, DateTimeOffset completedAt) =>
        RecordResult(IdempotencyRecordStatus.Failed, statusCode, result, completedAt);

    private void RecordResult(
        IdempotencyRecordStatus status,
        int statusCode,
        string? result,
        DateTimeOffset completedAt)
    {
        UtcTime.RequireNotBefore(completedAt, CreatedAt, nameof(completedAt));
        if (completedAt >= ExpiresAt)
        {
            throw new InvalidOperationException("An expired idempotency record cannot be completed.");
        }

        if (Status != IdempotencyRecordStatus.InProgress)
        {
            throw new InvalidOperationException("An idempotency result is immutable once recorded.");
        }

        if (statusCode is < 100 or > 599)
        {
            throw new ArgumentOutOfRangeException(nameof(statusCode));
        }

        Status = status;
        ResultStatusCode = statusCode;
        Result = DomainGuard.Optional(result, MaximumResultLength, nameof(result));
        CompletedAt = completedAt;
    }
}
