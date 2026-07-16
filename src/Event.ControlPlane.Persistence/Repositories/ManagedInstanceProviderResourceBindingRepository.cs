// ABOUTME: Implements the IManagedInstanceProviderResourceBindingRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class ManagedInstanceProviderResourceBindingRepository(ControlPlaneDbContext dbContext) :
    IManagedInstanceProviderResourceBindingRepository
{
    public async Task<IReadOnlyList<ManagedInstanceProviderResourceBinding>> ListByInstanceAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken) =>
        await dbContext.ManagedInstanceProviderResourceBindings
            .AsNoTracking()
            .Where(entity => entity.ManagedEventInstanceId == managedEventInstanceId)
            .OrderBy(entity => entity.Kind)
            .ThenBy(entity => entity.Role)
            .ToListAsync(cancellationToken);

    public async Task AddAsync(
        ManagedInstanceProviderResourceBinding binding,
        CancellationToken cancellationToken) =>
        await dbContext.ManagedInstanceProviderResourceBindings.AddAsync(binding, cancellationToken);

}
