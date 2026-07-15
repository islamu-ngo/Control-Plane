// ABOUTME: Defines the backup-snapshot persistence port for the Application layer.
// ABOUTME: Keeps BackupSnapshot entity access and query composition behind a repository boundary.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Observability;

namespace Event.ControlPlane.Application.Persistence;

public interface IBackupSnapshotRepository
{
    Task<BackupSnapshot?> GetLatestAsync(Guid managedEventInstanceId, CancellationToken cancellationToken);
    Task<PaginatedResult<BackupSnapshot>> ListAsync(
        IQuerySpecification<BackupSnapshot> specification,
        CancellationToken cancellationToken);
    Task AddAsync(BackupSnapshot snapshot, CancellationToken cancellationToken);
}
