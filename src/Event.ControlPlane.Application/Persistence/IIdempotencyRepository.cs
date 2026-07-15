// ABOUTME: Defines the idempotency-record persistence port for the Application layer.
// ABOUTME: Keeps IdempotencyRecord entities and completion state behind a repository boundary.

using Event.ControlPlane.Domain.Messaging;

namespace Event.ControlPlane.Application.Persistence;

public interface IIdempotencyRepository
{
    Task<IdempotencyRecord?> GetAsync(
        string route,
        string actorId,
        string key,
        CancellationToken cancellationToken);
    Task<bool> TryAddAsync(IdempotencyRecord record, CancellationToken cancellationToken);
    Task<bool> CompleteAsync(
        Guid id,
        int statusCode,
        string? result,
        DateTimeOffset completedAt,
        CancellationToken cancellationToken);
    Task<bool> FailAsync(
        Guid id,
        int statusCode,
        string? result,
        DateTimeOffset completedAt,
        CancellationToken cancellationToken);
}
