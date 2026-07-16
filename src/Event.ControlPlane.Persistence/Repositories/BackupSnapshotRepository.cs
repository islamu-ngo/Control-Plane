// ABOUTME: Implements the IBackupSnapshotRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Observability;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class BackupSnapshotRepository(ControlPlaneDbContext dbContext) :
    IBackupSnapshotRepository
{
    Task<BackupSnapshot?> IBackupSnapshotRepository.GetLatestAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken) =>
        dbContext.BackupSnapshots
            .AsNoTracking()
            .Where(entity => entity.ManagedEventInstanceId == managedEventInstanceId)
            .OrderByDescending(entity => entity.ObservedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<PaginatedResult<BackupSnapshot>> ListAsync(
        IQuerySpecification<BackupSnapshot> specification,
        CancellationToken cancellationToken) =>
        dbContext.BackupSnapshots.AsNoTracking().ToPageAsync(specification, cancellationToken);

    public async Task AddAsync(BackupSnapshot snapshot, CancellationToken cancellationToken) =>
        await dbContext.BackupSnapshots.AddAsync(snapshot, cancellationToken);

}
