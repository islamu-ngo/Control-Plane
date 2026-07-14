// ABOUTME: Defines transaction, durable operation lease, outbox, and audit persistence boundaries.
// ABOUTME: Keeps provider work outside transactions while making commit ownership explicit to use cases.

using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Operations;

namespace Event.ControlPlane.Application.Persistence;

public interface IUnitOfWork
{
    Task ExecuteInTransactionAsync(
        Func<CancellationToken, Task> operation,
        CancellationToken cancellationToken);

    Task<T> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken);
}

public interface IOperationLeaseManager
{
    Task<ProvisioningOperation?> TryClaimNextAsync(
        string leaseOwner,
        DateTimeOffset claimedAt,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken);

    Task<bool> HeartbeatAsync(
        Guid operationId,
        string leaseOwner,
        DateTimeOffset heartbeatAt,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken);

    Task<bool> ReleaseAsync(
        Guid operationId,
        string leaseOwner,
        DateTimeOffset releasedAt,
        CancellationToken cancellationToken);
}

public interface IOutboxDispatcher
{
    Task DispatchCommittedAsync(
        IReadOnlyCollection<Guid> messageIds,
        CancellationToken cancellationToken);
}

public interface IAuditWriter
{
    Task AppendAsync(AuditEntry auditEntry, CancellationToken cancellationToken);
}
