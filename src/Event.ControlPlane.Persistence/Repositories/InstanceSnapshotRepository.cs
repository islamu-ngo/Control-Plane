// ABOUTME: Implements the IInstanceSnapshotRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Observability;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.Persistence.Repositories;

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
