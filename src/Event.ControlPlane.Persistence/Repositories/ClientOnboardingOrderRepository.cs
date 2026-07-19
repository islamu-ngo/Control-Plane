// ABOUTME: Implements the IClientOnboardingOrderRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class ClientOnboardingOrderRepository(ControlPlaneDbContext dbContext) :
    IClientOnboardingOrderRepository
{
    Task<ClientOnboardingOrder?> IClientOnboardingOrderRepository.GetAsync(
        Guid partnerAccountId,
        Guid orderId,
        CancellationToken cancellationToken) =>
        dbContext.ClientOnboardingOrders
            .Include(entity => entity.Events
                .OrderBy(orderEvent => orderEvent.OccurredAt)
                .ThenBy(orderEvent => orderEvent.Id))
            .SingleOrDefaultAsync(
                entity => entity.Id == orderId && entity.PartnerAccountId == partnerAccountId,
                cancellationToken);

    async Task<ClientOnboardingOrder?> IClientOnboardingOrderRepository.ReloadAsync(
        Guid partnerAccountId,
        Guid orderId,
        CancellationToken cancellationToken)
    {
        var tracked = dbContext.ClientOnboardingOrders.Local.SingleOrDefault(entity =>
            entity.Id == orderId && entity.PartnerAccountId == partnerAccountId);
        if (tracked is null)
        {
            return await ((IClientOnboardingOrderRepository)this).GetAsync(
                partnerAccountId,
                orderId,
                cancellationToken);
        }

        await dbContext.Entry(tracked).ReloadAsync(cancellationToken);
        await dbContext.Entry(tracked)
            .Collection(entity => entity.Events)
            .LoadAsync(cancellationToken);
        return tracked;
    }

    public Task<ClientOnboardingOrder?> GetByExternalReferenceAsync(
        Guid partnerAccountId,
        string externalSource,
        string externalReference,
        CancellationToken cancellationToken) =>
        dbContext.ClientOnboardingOrders
            .Include(entity => entity.Events
                .OrderBy(orderEvent => orderEvent.OccurredAt)
                .ThenBy(orderEvent => orderEvent.Id))
            .SingleOrDefaultAsync(
                entity => entity.PartnerAccountId == partnerAccountId
                    && entity.ExternalSource == externalSource
                    && entity.ExternalReference == externalReference,
                cancellationToken);

    public Task<ClientOnboardingOrder?> GetByOperationIdAsync(
        Guid operationId,
        CancellationToken cancellationToken) =>
        dbContext.ClientOnboardingOrders
            .Include(entity => entity.Events
                .OrderBy(orderEvent => orderEvent.OccurredAt)
                .ThenBy(orderEvent => orderEvent.Id))
            .SingleOrDefaultAsync(
                entity => entity.CurrentOperationId == operationId,
                cancellationToken);

    public async Task<bool> TryAddAsync(
        ClientOnboardingOrder order,
        CancellationToken cancellationToken)
    {
        await dbContext.ClientOnboardingOrders.AddAsync(order, cancellationToken);
        if (dbContext.Database.CurrentTransaction is not null)
        {
            return true;
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (IsOnboardingExternalReferenceConflict(exception))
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

    public async Task<IReadOnlyList<ClientOnboardingOrder>> ListByCustomerAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        int maximumCount,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumCount);
        return await dbContext.ClientOnboardingOrders
            .AsNoTracking()
            .Where(entity => entity.PartnerAccountId == partnerAccountId
                && entity.CustomerAccountId == customerAccountId)
            .OrderByDescending(entity => entity.UpdatedAt)
            .ThenByDescending(entity => entity.Id)
            .Take(maximumCount)
            .ToListAsync(cancellationToken);
    }

    public Task<int> CountActiveByCustomerAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        CancellationToken cancellationToken) =>
        dbContext.ClientOnboardingOrders.CountAsync(
            entity => entity.PartnerAccountId == partnerAccountId
                && entity.CustomerAccountId == customerAccountId
                && entity.State != ClientOnboardingOrderState.Completed
                && entity.State != ClientOnboardingOrderState.Failed
                && entity.State != ClientOnboardingOrderState.Cancelled,
            cancellationToken);

    public Task<int> CountActiveDedicatedReservationsByCustomerAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        CancellationToken cancellationToken) =>
        dbContext.ClientOnboardingOrders.CountAsync(
            order => order.PartnerAccountId == partnerAccountId
                && order.CustomerAccountId == customerAccountId
                && order.FulfillmentMode == ClientFulfillmentMode.DedicatedInstance
                && order.PreparedManagedInstanceId == null
                && order.CurrentOperationId != null
                && dbContext.ProvisioningOperations.Any(operation =>
                    operation.Id == order.CurrentOperationId
                    && operation.ClientOnboardingOrderId == order.Id
                    && (operation.Status == ProvisioningOperationStatus.Pending
                        || operation.Status == ProvisioningOperationStatus.Running)),
            cancellationToken);

    public Task<bool> HasActiveDedicatedReservationAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid orderId,
        Guid rootOperationId,
        CancellationToken cancellationToken) =>
        dbContext.ClientOnboardingOrders.AnyAsync(
            order => order.Id == orderId
                && order.PartnerAccountId == partnerAccountId
                && order.CustomerAccountId == customerAccountId
                && order.FulfillmentMode == ClientFulfillmentMode.DedicatedInstance
                && order.PreparedManagedInstanceId == null
                && order.CurrentOperationId == rootOperationId
                && dbContext.ProvisioningOperations.Any(operation =>
                    operation.Id == rootOperationId
                    && operation.ClientOnboardingOrderId == order.Id
                    && (operation.Status == ProvisioningOperationStatus.Pending
                        || operation.Status == ProvisioningOperationStatus.Running)),
            cancellationToken);

    private static bool IsOnboardingExternalReferenceConflict(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "ix_client_onboarding_orders_partner_account_id_external_source_external_reference"
        };

}
