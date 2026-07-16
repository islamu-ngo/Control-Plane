// ABOUTME: Implements the IInfrastructureConnectionRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class InfrastructureConnectionRepository(ControlPlaneDbContext dbContext) :
    IInfrastructureConnectionRepository
{
    Task<InfrastructureConnection?> IInfrastructureConnectionRepository.GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        dbContext.InfrastructureConnections.SingleOrDefaultAsync(entity => entity.Id == id, cancellationToken);

    async Task<InfrastructureConnection?> IInfrastructureConnectionRepository.ReloadAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var tracked = dbContext.InfrastructureConnections.Local.SingleOrDefault(entity => entity.Id == id);
        if (tracked is null)
        {
            return await dbContext.InfrastructureConnections.SingleOrDefaultAsync(
                entity => entity.Id == id,
                cancellationToken);
        }

        await dbContext.Entry(tracked).ReloadAsync(cancellationToken);
        return tracked;
    }

    public Task<PaginatedResult<InfrastructureConnection>> ListAsync(
        IQuerySpecification<InfrastructureConnection> specification,
        CancellationToken cancellationToken) =>
        dbContext.InfrastructureConnections.AsNoTracking().ToPageAsync(specification, cancellationToken);

    public async Task AddAsync(InfrastructureConnection connection, CancellationToken cancellationToken) =>
        await dbContext.InfrastructureConnections.AddAsync(connection, cancellationToken);

}
