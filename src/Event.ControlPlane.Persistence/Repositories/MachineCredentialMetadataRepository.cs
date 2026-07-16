// ABOUTME: Implements the IMachineCredentialMetadataRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Registration;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class MachineCredentialMetadataRepository(ControlPlaneDbContext dbContext) :
    IMachineCredentialMetadataRepository
{
    Task<MachineCredentialMetadata?> IMachineCredentialMetadataRepository.GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        dbContext.MachineCredentialMetadata.SingleOrDefaultAsync(entity => entity.Id == id, cancellationToken);

    public Task<MachineCredentialMetadata?> GetActiveByDirectionAsync(
        Guid managedEventInstanceId,
        MachineCredentialDirection direction,
        DateTimeOffset activeAt,
        CancellationToken cancellationToken) =>
        dbContext.MachineCredentialMetadata
            .AsNoTracking()
            .SingleOrDefaultAsync(
                entity => entity.ManagedEventInstanceId == managedEventInstanceId
                    && entity.Direction == direction
                    && entity.Status == MachineCredentialStatus.Active
                    && entity.ExpiresAt > activeAt,
                cancellationToken);

    public async Task<IReadOnlyList<MachineCredentialMetadata>> ListByInstanceIdAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken) =>
        await dbContext.MachineCredentialMetadata
            .AsNoTracking()
            .Where(entity => entity.ManagedEventInstanceId == managedEventInstanceId)
            .OrderBy(entity => entity.CreatedAt)
            .ToListAsync(cancellationToken);

    public async Task AddAsync(MachineCredentialMetadata credential, CancellationToken cancellationToken) =>
        await dbContext.MachineCredentialMetadata.AddAsync(credential, cancellationToken);

}
