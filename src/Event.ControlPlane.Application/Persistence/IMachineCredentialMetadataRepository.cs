// ABOUTME: Defines the machine-credential metadata persistence port.
// ABOUTME: Keeps MachineCredentialMetadata entities behind a repository boundary.

using Event.ControlPlane.Domain.Registration;

namespace Event.ControlPlane.Application.Persistence;

public interface IMachineCredentialMetadataRepository
{
    Task<MachineCredentialMetadata?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<MachineCredentialMetadata?> GetActiveByDirectionAsync(
        Guid managedEventInstanceId,
        MachineCredentialDirection direction,
        DateTimeOffset activeAt,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<MachineCredentialMetadata>> ListByInstanceIdAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken);
    Task AddAsync(MachineCredentialMetadata credential, CancellationToken cancellationToken);
}
