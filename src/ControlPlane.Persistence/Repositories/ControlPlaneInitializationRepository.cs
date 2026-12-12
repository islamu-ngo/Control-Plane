// ABOUTME: Implements the IControlPlaneInitializationRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using ControlPlane.Application.Persistence;
using ControlPlane.Domain.Accounts;
using Microsoft.EntityFrameworkCore;

namespace ControlPlane.Persistence.Repositories;

internal sealed class ControlPlaneInitializationRepository(ControlPlaneDbContext dbContext) :
    IControlPlaneInitializationRepository
{
    Task<ControlPlaneInitialization?> IControlPlaneInitializationRepository.GetAsync(
        CancellationToken cancellationToken) =>
        dbContext.ControlPlaneInitialization
            .AsNoTracking()
            .SingleOrDefaultAsync(
                entity => entity.Id == ControlPlaneInitialization.SingletonId,
                cancellationToken);

    async Task<ControlPlaneInitialization> IControlPlaneInitializationRepository.GetForUpdateAsync(
        CancellationToken cancellationToken)
    {
        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "The Control Plane initialization lock requires an active database transaction.");
        }

        return await dbContext.ControlPlaneInitialization
            .FromSqlRaw(
                "SELECT control_plane_initialization.*, xmin FROM control_plane_initialization WHERE id = {0} FOR UPDATE",
                ControlPlaneInitialization.SingletonId)
            .SingleAsync(cancellationToken);
    }

}
