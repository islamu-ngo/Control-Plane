// ABOUTME: Implements the ICustomerProvisioningProfileRevisionRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Onboarding;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class CustomerProvisioningProfileRevisionRepository(ControlPlaneDbContext dbContext) :
    ICustomerProvisioningProfileRevisionRepository
{
    public Task<CustomerProvisioningProfileRevision?> GetByIdAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid id,
        CancellationToken cancellationToken) =>
        dbContext.CustomerProvisioningProfileRevisions.SingleOrDefaultAsync(
            entity => entity.Id == id
                && entity.PartnerAccountId == partnerAccountId
                && entity.CustomerAccountId == customerAccountId,
            cancellationToken);

    public Task<CustomerProvisioningProfileRevision?> GetAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        long revision,
        CancellationToken cancellationToken) =>
        dbContext.CustomerProvisioningProfileRevisions.SingleOrDefaultAsync(
            entity => entity.PartnerAccountId == partnerAccountId
                && entity.CustomerAccountId == customerAccountId
                && entity.Revision == revision,
            cancellationToken);

    public async Task<CustomerProvisioningProfileRevision?> ReloadAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        long revision,
        CancellationToken cancellationToken)
    {
        var tracked = dbContext.CustomerProvisioningProfileRevisions.Local.SingleOrDefault(entity =>
            entity.PartnerAccountId == partnerAccountId
            && entity.CustomerAccountId == customerAccountId
            && entity.Revision == revision);
        if (tracked is null)
        {
            return await dbContext.CustomerProvisioningProfileRevisions.SingleOrDefaultAsync(entity =>
                entity.PartnerAccountId == partnerAccountId
                && entity.CustomerAccountId == customerAccountId
                && entity.Revision == revision,
                cancellationToken);
        }

        await dbContext.Entry(tracked).ReloadAsync(cancellationToken);
        return tracked;
    }

    public Task<int> CountByCustomerAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        CancellationToken cancellationToken) =>
        dbContext.CustomerProvisioningProfileRevisions.CountAsync(
            entity => entity.PartnerAccountId == partnerAccountId
                && entity.CustomerAccountId == customerAccountId,
            cancellationToken);

    public Task<CustomerProvisioningProfileRevision?> GetLatestAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        CancellationToken cancellationToken) =>
        dbContext.CustomerProvisioningProfileRevisions
            .Where(entity => entity.PartnerAccountId == partnerAccountId
                && entity.CustomerAccountId == customerAccountId)
            .OrderByDescending(entity => entity.Revision)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<CustomerProvisioningProfileRevision>> ListAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        CancellationToken cancellationToken) =>
        await dbContext.CustomerProvisioningProfileRevisions
            .AsNoTracking()
            .Where(entity => entity.PartnerAccountId == partnerAccountId
                && entity.CustomerAccountId == customerAccountId)
            .OrderByDescending(entity => entity.Revision)
            .Take(100)
            .ToListAsync(cancellationToken);

    public async Task<bool> TryAddAsync(
        CustomerProvisioningProfileRevision revision,
        CancellationToken cancellationToken)
    {
        await dbContext.CustomerProvisioningProfileRevisions.AddAsync(revision, cancellationToken);
        if (dbContext.Database.CurrentTransaction is not null)
        {
            return true;
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (IsProfileRevisionConflict(exception))
        {
            foreach (var entry in dbContext.ChangeTracker.Entries()
                         .Where(entry => entry.State == EntityState.Added)
                         .ToArray())
            {
                entry.State = EntityState.Detached;
            }

            return false;
        }
    }

    private static bool IsProfileRevisionConflict(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "ix_customer_provisioning_profile_revisions_partner_account_id_"
        };

}
