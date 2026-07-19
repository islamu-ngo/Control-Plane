// ABOUTME: Implements the IProviderReconciliationSnapshotRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Observability;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class ProviderReconciliationSnapshotRepository(ControlPlaneDbContext dbContext) :
    IProviderReconciliationSnapshotRepository
{
    public async Task AcquireMutationLockAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken)
    {
        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "Provider reconciliation mutation locks require an active database transaction.");
        }

        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({managedEventInstanceId.ToString("D")}, {0x43505245434F4E43L}))",
            cancellationToken);
    }

    Task<ProviderReconciliationSnapshot?> IProviderReconciliationSnapshotRepository.GetLatestAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken) =>
        dbContext.ProviderReconciliationSnapshots
            .AsNoTracking()
            .Where(entity => entity.ManagedEventInstanceId == managedEventInstanceId)
            .OrderByDescending(entity => entity.ObservedAt)
            .ThenByDescending(entity => entity.Id)
            .FirstOrDefaultAsync(cancellationToken);

    Task<ProviderReconciliationSnapshot?>
        IProviderReconciliationSnapshotRepository.GetInObservationBucketAsync(
            Guid managedEventInstanceId,
            string materialHash,
            long observationBucket,
            CancellationToken cancellationToken) =>
        dbContext.ProviderReconciliationSnapshots
            .AsNoTracking()
            .SingleOrDefaultAsync(
                entity => entity.ManagedEventInstanceId == managedEventInstanceId
                    && entity.MaterialHash == materialHash
                    && entity.ObservationBucket == observationBucket,
                cancellationToken);

    public async Task<IReadOnlyList<ProviderReconciliationSnapshot>> ListLatestAsync(
        Guid managedEventInstanceId,
        int maximumCount,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumCount);
        return await dbContext.ProviderReconciliationSnapshots
            .AsNoTracking()
            .Where(entity => entity.ManagedEventInstanceId == managedEventInstanceId)
            .OrderByDescending(entity => entity.ObservedAt)
            .ThenByDescending(entity => entity.Id)
            .Take(maximumCount)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> TryAddAsync(
        ProviderReconciliationSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        await dbContext.ProviderReconciliationSnapshots.AddAsync(snapshot, cancellationToken);
        if (dbContext.Database.CurrentTransaction is not null)
        {
            return true;
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (IsProviderReconciliationSnapshotConflict(exception))
        {
            dbContext.Entry(snapshot).State = EntityState.Detached;
            return false;
        }
    }

    public async Task PruneAsync(
        Guid managedEventInstanceId,
        int maximumExistingCount,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumExistingCount);
        var staleIds = await dbContext.ProviderReconciliationSnapshots
            .Where(entity => entity.ManagedEventInstanceId == managedEventInstanceId)
            .OrderByDescending(entity => entity.ObservedAt)
            .ThenByDescending(entity => entity.Id)
            .Skip(maximumExistingCount)
            .Select(entity => entity.Id)
            .ToArrayAsync(cancellationToken);
        if (staleIds.Length > 0)
        {
            await dbContext.ProviderReconciliationSnapshots
                .Where(entity => staleIds.Contains(entity.Id))
                .ExecuteDeleteAsync(cancellationToken);
        }
    }

    private static bool IsProviderReconciliationSnapshotConflict(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "ux_provider_reconciliation_snapshot_material_bucket"
        };

}
