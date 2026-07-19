// ABOUTME: Implements the ISupportGrantRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Support;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class SupportGrantRepository(ControlPlaneDbContext dbContext) :
    ISupportGrantRepository
{
    Task<SupportGrant?> ISupportGrantRepository.GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.SupportGrants.SingleOrDefaultAsync(entity => entity.Id == id, cancellationToken);

    public async Task<SupportGrant?> ReloadAsync(Guid id, CancellationToken cancellationToken)
    {
        var tracked = dbContext.SupportGrants.Local.SingleOrDefault(entity => entity.Id == id);
        if (tracked is null)
        {
            return await dbContext.SupportGrants.SingleOrDefaultAsync(
                entity => entity.Id == id,
                cancellationToken);
        }

        await dbContext.Entry(tracked).ReloadAsync(cancellationToken);
        return tracked;
    }

    Task<SupportGrant?> ISupportGrantRepository.GetByIdNoTrackingAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        dbContext.SupportGrants
            .AsNoTracking()
            .SingleOrDefaultAsync(entity => entity.Id == id, cancellationToken);

    public Task<PaginatedResult<SupportGrant>> ListAsync(
        IQuerySpecification<SupportGrant> specification,
        CancellationToken cancellationToken) =>
        dbContext.SupportGrants.AsNoTracking().ToPageAsync(specification, cancellationToken);

    public async Task AddAsync(SupportGrant supportGrant, CancellationToken cancellationToken) =>
        await dbContext.SupportGrants.AddAsync(supportGrant, cancellationToken);

}
