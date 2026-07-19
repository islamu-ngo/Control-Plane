// ABOUTME: Implements the IPartnerAccountRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class PartnerAccountRepository(ControlPlaneDbContext dbContext) :
    IPartnerAccountRepository
{
    public async Task AcquireCapacityLockAsync(
        Guid partnerAccountId,
        CancellationToken cancellationToken)
    {
        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Capacity locks require an active database transaction.");
        }

        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({partnerAccountId.ToString("D")}, {0x4350434150414349L}))",
            cancellationToken);
    }

    public Task<PartnerAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.PartnerAccounts.SingleOrDefaultAsync(entity => entity.Id == id, cancellationToken);

    public async Task<PartnerAccount?> ReloadAsync(Guid id, CancellationToken cancellationToken)
    {
        var tracked = dbContext.PartnerAccounts.Local.SingleOrDefault(entity => entity.Id == id);
        if (tracked is null)
        {
            return await dbContext.PartnerAccounts.SingleOrDefaultAsync(
                entity => entity.Id == id,
                cancellationToken);
        }

        await dbContext.Entry(tracked).ReloadAsync(cancellationToken);
        await dbContext.Entry(tracked.CapacityPolicy).ReloadAsync(cancellationToken);
        return tracked;
    }

    public Task<PartnerAccount?> GetActiveAsync(CancellationToken cancellationToken) =>
        dbContext.PartnerAccounts.SingleOrDefaultAsync(
            entity => entity.Status == AccountStatus.Active,
            cancellationToken);

    public async Task AddAsync(PartnerAccount partnerAccount, CancellationToken cancellationToken) =>
        await dbContext.PartnerAccounts.AddAsync(partnerAccount, cancellationToken);

}
