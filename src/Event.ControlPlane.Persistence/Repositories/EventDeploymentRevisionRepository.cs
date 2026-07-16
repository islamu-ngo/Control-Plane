// ABOUTME: Implements the IEventDeploymentRevisionRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Deployments;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class EventDeploymentRevisionRepository(ControlPlaneDbContext dbContext) :
    IEventDeploymentRevisionRepository
{
    public Task<EventDeploymentRevision?> GetAsync(
        Guid deploymentId,
        long revision,
        CancellationToken cancellationToken) =>
        dbContext.EventDeploymentRevisions.SingleOrDefaultAsync(
            entity => entity.DeploymentId == deploymentId && entity.Revision == revision,
            cancellationToken);

    public async Task<EventDeploymentRevision?> ReloadAsync(
        Guid deploymentId,
        long revision,
        CancellationToken cancellationToken)
    {
        var tracked = dbContext.EventDeploymentRevisions.Local.SingleOrDefault(entity =>
            entity.DeploymentId == deploymentId && entity.Revision == revision);
        if (tracked is null)
        {
            return await dbContext.EventDeploymentRevisions.SingleOrDefaultAsync(entity =>
                entity.DeploymentId == deploymentId && entity.Revision == revision,
                cancellationToken);
        }

        await dbContext.Entry(tracked).ReloadAsync(cancellationToken);
        return tracked;
    }

    public Task<EventDeploymentRevision?> GetLatestAsync(
        Guid deploymentId,
        CancellationToken cancellationToken) =>
        dbContext.EventDeploymentRevisions
            .Where(entity => entity.DeploymentId == deploymentId)
            .OrderByDescending(entity => entity.Revision)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddAsync(
        EventDeploymentRevision revision,
        CancellationToken cancellationToken) =>
        await dbContext.EventDeploymentRevisions.AddAsync(revision, cancellationToken);

}
