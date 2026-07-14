// ABOUTME: Coordinates atomic idempotency-key reservation, replay, and conflicting-request rejection.
// ABOUTME: Keeps HTTP concerns outside Application while returning only the stored response needed by callers.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Domain.Messaging;

namespace Event.ControlPlane.Application.Persistence;

public enum IdempotencyDecision
{
    Acquired,
    Replay,
    Conflict,
    InProgress,
    Expired
}

public sealed record IdempotencyDecisionResult(
    IdempotencyDecision Decision,
    Guid RecordId,
    int? StatusCode = null,
    string? Result = null);

public sealed class IdempotencyService(
    IIdempotencyRepository repository,
    IClock clock,
    IUuidGenerator uuidGenerator)
{
    public async Task<IdempotencyDecisionResult> BeginAsync(
        string route,
        string actorId,
        string key,
        ReadOnlyMemory<byte> requestHash,
        TimeSpan retention,
        CancellationToken cancellationToken)
    {
        if (retention <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(retention));
        }

        var now = clock.UtcNow;
        var existing = await repository.GetAsync(route, actorId, key, cancellationToken);
        if (existing is not null)
        {
            return Decide(existing, requestHash.Span, now);
        }

        var record = IdempotencyRecord.CreateSha256(
            uuidGenerator.New(),
            route,
            actorId,
            key,
            requestHash.Span,
            now,
            now.Add(retention));
        if (await repository.TryAddAsync(record, cancellationToken))
        {
            return new IdempotencyDecisionResult(IdempotencyDecision.Acquired, record.Id);
        }

        existing = await repository.GetAsync(route, actorId, key, cancellationToken)
            ?? throw new InvalidOperationException("The competing idempotency reservation could not be loaded.");
        return Decide(existing, requestHash.Span, now);
    }

    public Task<bool> CompleteAsync(
        Guid recordId,
        int statusCode,
        string? result,
        CancellationToken cancellationToken) =>
        repository.CompleteAsync(recordId, statusCode, result, clock.UtcNow, cancellationToken);

    public Task<bool> FailAsync(
        Guid recordId,
        int statusCode,
        string? result,
        CancellationToken cancellationToken) =>
        repository.FailAsync(recordId, statusCode, result, clock.UtcNow, cancellationToken);

    private static IdempotencyDecisionResult Decide(
        IdempotencyRecord record,
        ReadOnlySpan<byte> requestHash,
        DateTimeOffset now)
    {
        if (!record.MatchesRequestHash(requestHash))
        {
            return new IdempotencyDecisionResult(IdempotencyDecision.Conflict, record.Id);
        }

        if (record.CanReplayAt(now))
        {
            return new IdempotencyDecisionResult(
                IdempotencyDecision.Replay,
                record.Id,
                record.ResultStatusCode,
                record.Result);
        }

        return new IdempotencyDecisionResult(
            now >= record.ExpiresAt ? IdempotencyDecision.Expired : IdempotencyDecision.InProgress,
            record.Id);
    }
}
