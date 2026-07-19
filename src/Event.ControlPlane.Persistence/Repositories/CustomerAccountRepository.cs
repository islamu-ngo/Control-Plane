// ABOUTME: Implements the ICustomerAccountRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class CustomerAccountRepository(ControlPlaneDbContext dbContext) :
    ICustomerAccountRepository
{
    Task<CustomerAccount?> ICustomerAccountRepository.GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.CustomerAccounts.SingleOrDefaultAsync(entity => entity.Id == id, cancellationToken);

    async Task<CustomerAccount?> ICustomerAccountRepository.ReloadAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var tracked = dbContext.CustomerAccounts.Local.SingleOrDefault(entity => entity.Id == id);
        if (tracked is null)
        {
            return await dbContext.CustomerAccounts.SingleOrDefaultAsync(
                entity => entity.Id == id,
                cancellationToken);
        }

        await dbContext.Entry(tracked).ReloadAsync(cancellationToken);
        return tracked;
    }

    public Task<int> CountActiveAsync(
        Guid partnerAccountId,
        CancellationToken cancellationToken) =>
        dbContext.CustomerAccounts.CountAsync(
            entity => entity.PartnerAccountId == partnerAccountId
                && entity.Status == AccountStatus.Active,
            cancellationToken);

    public Task<CustomerAccount?> GetByExternalReferenceAsync(
        Guid partnerAccountId,
        string externalReference,
        CancellationToken cancellationToken) =>
        dbContext.CustomerAccounts.SingleOrDefaultAsync(
            entity => entity.PartnerAccountId == partnerAccountId
                && entity.ExternalReference == externalReference,
            cancellationToken);

    public Task<PaginatedResult<CustomerAccount>> ListAsync(
        IQuerySpecification<CustomerAccount> specification,
        CancellationToken cancellationToken) =>
        dbContext.CustomerAccounts.AsNoTracking().ToPageAsync(specification, cancellationToken);

    public async Task AddAsync(CustomerAccount customerAccount, CancellationToken cancellationToken) =>
        await dbContext.CustomerAccounts.AddAsync(customerAccount, cancellationToken);

    public async Task<bool> TryAddAsync(
        CustomerAccount customerAccount,
        CancellationToken cancellationToken)
    {
        await dbContext.CustomerAccounts.AddAsync(customerAccount, cancellationToken);
        if (dbContext.Database.CurrentTransaction is not null)
        {
            return true;
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (IsCustomerExternalReferenceConflict(exception))
        {
            dbContext.Entry(customerAccount).State = EntityState.Detached;
            return false;
        }
    }

    private static bool IsCustomerExternalReferenceConflict(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "ix_customer_accounts_partner_account_id_external_reference"
        };
}
