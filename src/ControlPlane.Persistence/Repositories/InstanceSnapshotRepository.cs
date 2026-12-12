// ABOUTME: Implements the IInstanceSnapshotRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using ControlPlane.Application.Persistence;
using ControlPlane.Domain.Observability;
using Microsoft.EntityFrameworkCore;

namespace ControlPlane.Persistence.Repositories;

internal sealed class InstanceSnapshotRepository(ControlPlaneDbContext dbContext) :
    IInstanceSnapshotRepository
{
    Task<InstanceSnapshot?> IInstanceSnapshotRepository.GetLatestAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken) =>
        dbContext.InstanceSnapshots
            .AsNoTracking()
            .Where(entity => entity.ManagedEventInstanceId == managedEventInstanceId)
            .OrderByDescending(entity => entity.ObservedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddAsync(InstanceSnapshot snapshot, CancellationToken cancellationToken) =>
        await dbContext.InstanceSnapshots.AddAsync(snapshot, cancellationToken);

}
