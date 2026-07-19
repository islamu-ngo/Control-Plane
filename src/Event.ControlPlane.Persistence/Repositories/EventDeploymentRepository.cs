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
    public async Task AcquireMutationLockAsync(Guid id, CancellationToken cancellationToken)
    {
        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "Deployment mutation locks require an active database transaction.");
        }

        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({id.ToString("D")}, {0x4445504C4F594D54L}))",
            cancellationToken);
    }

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
        await dbContext.Entry(tracked.DesiredState).ReloadAsync(cancellationToken);
        await dbContext.Entry(tracked.DesiredState.Domains).ReloadAsync(cancellationToken);
        await dbContext.Entry(tracked.DesiredState.Identity).ReloadAsync(cancellationToken);
        await dbContext.Entry(tracked.DesiredState.Storage).ReloadAsync(cancellationToken);
        await dbContext.Entry(tracked.DesiredState.Email).ReloadAsync(cancellationToken);
        await dbContext.Entry(tracked.DesiredState.Secrets).ReloadAsync(cancellationToken);
        return tracked;
    }

    public Task<PaginatedResult<EventDeployment>> ListAsync(
        IQuerySpecification<EventDeployment> specification,
        CancellationToken cancellationToken) =>
        dbContext.EventDeployments.AsNoTracking().ToPageAsync(specification, cancellationToken);

    public async Task AddAsync(EventDeployment deployment, CancellationToken cancellationToken) =>
        await dbContext.EventDeployments.AddAsync(deployment, cancellationToken);

}
