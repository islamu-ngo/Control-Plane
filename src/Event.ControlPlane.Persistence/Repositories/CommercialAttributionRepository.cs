// ABOUTME: Implements the ICommercialAttributionRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Evidence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class CommercialAttributionRepository(ControlPlaneDbContext dbContext) :
    ICommercialAttributionRepository
{
    public Task<PaginatedResult<CommercialAttributionEntry>> ListAsync(
        IQuerySpecification<CommercialAttributionEntry> specification,
        CancellationToken cancellationToken) =>
        dbContext.CommercialAttributionEntries.AsNoTracking().ToPageAsync(specification, cancellationToken);

    public async Task AddAsync(CommercialAttributionEntry entry, CancellationToken cancellationToken) =>
        await dbContext.CommercialAttributionEntries.AddAsync(entry, cancellationToken);

    public async Task<bool> TryAddAsync(
        CommercialAttributionEntry entry,
        CancellationToken cancellationToken)
    {
        await dbContext.CommercialAttributionEntries.AddAsync(entry, cancellationToken);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: "ux_commercial_attribution_partner_fact_key"
            })
        {
            dbContext.Entry(entry).State = EntityState.Detached;
            return false;
        }
    }

}
