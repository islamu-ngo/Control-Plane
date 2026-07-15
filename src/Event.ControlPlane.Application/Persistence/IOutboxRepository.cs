// ABOUTME: Defines the transactional outbox-message persistence port.
// ABOUTME: Keeps OutboxMessage entities, delivery claims, and state transitions behind a repository boundary.

using Event.ControlPlane.Domain.Messaging;

namespace Event.ControlPlane.Application.Persistence;

public interface IOutboxRepository
{
    Task<OutboxMessage?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<OutboxMessage>> ListDueAsync(
        DateTimeOffset dueAt,
        int maximumCount,
        CancellationToken cancellationToken);

    Task<OutboxMessage?> TryMarkAsProcessingAsync(
        Guid id,
        string claimOwner,
        DateTimeOffset processingAt,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken);

    Task<bool> MarkCompletedAsync(
        Guid id,
        string claimOwner,
        DateTimeOffset completedAt,
        CancellationToken cancellationToken);

    Task<bool> MarkFailedAsync(
        Guid id,
        string claimOwner,
        string redactedError,
        DateTimeOffset failedAt,
        int initialRetryDelaySeconds,
        int maxRetryDelaySeconds,
        CancellationToken cancellationToken);

    Task<bool> MarkDeadLetteredAsync(
        Guid id,
        string claimOwner,
        string redactedError,
        DateTimeOffset deadLetteredAt,
        CancellationToken cancellationToken);

    Task AddAsync(OutboxMessage message, CancellationToken cancellationToken);
}
