// ABOUTME: Defines the provider-reconciliation snapshot persistence port.
// ABOUTME: Keeps reconciliation snapshots, mutation locks, and pruning behind a repository boundary.

using Event.ControlPlane.Domain.Observability;

namespace Event.ControlPlane.Application.Persistence;

public interface IProviderReconciliationSnapshotRepository
{
    Task AcquireMutationLockAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken);
    Task<ProviderReconciliationSnapshot?> GetLatestAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken);
    Task<ProviderReconciliationSnapshot?> GetInObservationBucketAsync(
        Guid managedEventInstanceId,
        string materialHash,
        long observationBucket,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<ProviderReconciliationSnapshot>> ListLatestAsync(
        Guid managedEventInstanceId,
        int maximumCount,
        CancellationToken cancellationToken);
    Task<bool> TryAddAsync(
        ProviderReconciliationSnapshot snapshot,
        CancellationToken cancellationToken);
    Task PruneAsync(
        Guid managedEventInstanceId,
        int maximumExistingCount,
        CancellationToken cancellationToken);
}
