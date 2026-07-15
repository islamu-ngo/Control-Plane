// ABOUTME: Models idempotent write-result replay state using only a fixed-length request hash.
// ABOUTME: Bounds serialized results and makes completed or failed records immutable until expiry.

using System.Security.Cryptography;
using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Messaging;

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
