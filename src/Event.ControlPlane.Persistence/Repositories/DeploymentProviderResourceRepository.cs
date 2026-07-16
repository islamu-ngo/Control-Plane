// ABOUTME: Implements the IDeploymentProviderResourceRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Operations;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class DeploymentProviderResourceRepository(ControlPlaneDbContext dbContext) :
    IDeploymentProviderResourceRepository
{
    public Task<DeploymentProviderResource?> GetAsync(
        Guid deploymentId,
        DeploymentProviderResourceKind kind,
        string logicalKey,
        CancellationToken cancellationToken) =>
        dbContext.DeploymentProviderResources.SingleOrDefaultAsync(
            entity => entity.DeploymentId == deploymentId
                && entity.Kind == kind
                && entity.LogicalKey == logicalKey,
            cancellationToken);

    public async Task<IReadOnlyList<DeploymentProviderResource>> ListByDeploymentAsync(
        Guid deploymentId,
        CancellationToken cancellationToken) =>
        await dbContext.DeploymentProviderResources
            .AsNoTracking()
            .Where(entity => entity.DeploymentId == deploymentId)
            .OrderBy(entity => entity.Kind)
            .ThenBy(entity => entity.LogicalKey)
            .ToListAsync(cancellationToken);

    public async Task AddAsync(
        DeploymentProviderResource resource,
        CancellationToken cancellationToken) =>
        await dbContext.DeploymentProviderResources.AddAsync(resource, cancellationToken);

}
