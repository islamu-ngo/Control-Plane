// ABOUTME: Defines the instance-snapshot persistence port for the Application layer.
// ABOUTME: Keeps InstanceSnapshot entities behind a capability-specific repository boundary.

using Event.ControlPlane.Domain.Observability;

namespace Event.ControlPlane.Application.Persistence;

public interface IInstanceSnapshotRepository
{
    Task<InstanceSnapshot?> GetLatestAsync(Guid managedEventInstanceId, CancellationToken cancellationToken);
    Task AddAsync(InstanceSnapshot snapshot, CancellationToken cancellationToken);
}
