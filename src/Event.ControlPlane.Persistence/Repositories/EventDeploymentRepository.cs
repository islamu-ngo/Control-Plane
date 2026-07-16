// ABOUTME: Implements the IEventDeploymentRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Deployments;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class EventDeploymentRepository(ControlPlaneDbContext dbContext) :
    IEventDeploymentRepository
{
    Task<EventDeployment?> IEventDeploymentRepository.GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.EventDeployments.SingleOrDefaultAsync(entity => entity.Id == id, cancellationToken);

    async Task<EventDeployment?> IEventDeploymentRepository.ReloadAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var tracked = dbContext.EventDeployments.Local.SingleOrDefault(entity => entity.Id == id);
        if (tracked is null)
        {
            return await dbContext.EventDeployments.SingleOrDefaultAsync(
                entity => entity.Id == id,
                cancellationToken);
        }

        await dbContext.Entry(tracked).ReloadAsync(cancellationToken);
        return tracked;
    }

    public Task<PaginatedResult<EventDeployment>> ListAsync(
        IQuerySpecification<EventDeployment> specification,
        CancellationToken cancellationToken) =>
        dbContext.EventDeployments.AsNoTracking().ToPageAsync(specification, cancellationToken);

    public async Task AddAsync(EventDeployment deployment, CancellationToken cancellationToken) =>
        await dbContext.EventDeployments.AddAsync(deployment, cancellationToken);

}
