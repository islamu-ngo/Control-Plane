// ABOUTME: Implements the IProvisioningOperationRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Operations;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class ProvisioningOperationRepository(ControlPlaneDbContext dbContext) :
    IProvisioningOperationRepository
{
    Task<ProvisioningOperation?> IProvisioningOperationRepository.GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        dbContext.ProvisioningOperations
            .Include(entity => entity.Attempts)
            .SingleOrDefaultAsync(entity => entity.Id == id, cancellationToken);

    async Task<ProvisioningOperation?> IProvisioningOperationRepository.ReloadAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var tracked = dbContext.ProvisioningOperations.Local.SingleOrDefault(entity => entity.Id == id);
        if (tracked is null)
        {
            return await ((IProvisioningOperationRepository)this).GetByIdAsync(id, cancellationToken);
        }

        await dbContext.Entry(tracked).ReloadAsync(cancellationToken);
        await dbContext.Entry(tracked)
            .Collection(entity => entity.Attempts)
            .LoadAsync(cancellationToken);
        return tracked;
    }

    public Task<int> CountActiveAsync(CancellationToken cancellationToken) =>
        ActiveLogicalOperations().CountAsync(cancellationToken);

    public Task<int> CountActiveByDeploymentAsync(
        Guid deploymentId,
        CancellationToken cancellationToken) =>
        ActiveOperationDeploymentIds().CountAsync(
            candidate => candidate == deploymentId,
            cancellationToken);

    public Task<int> GetMaximumActiveByDeploymentAsync(CancellationToken cancellationToken) =>
        ActiveOperationDeploymentIds()
            .Where(deploymentId => deploymentId != null)
            .GroupBy(deploymentId => deploymentId)
            .Select(group => group.Count())
            .DefaultIfEmpty(0)
            .MaxAsync(cancellationToken);

    public async Task<PaginatedResult<ProvisioningOperation>> ListByCustomerAsync(
        Guid customerAccountId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var query = dbContext.ProvisioningOperations
            .AsNoTracking()
            .Where(operation =>
                operation.DeploymentId != null
                    && dbContext.EventDeployments.Any(deployment =>
                        deployment.Id == operation.DeploymentId
                        && deployment.CustomerAccountId == customerAccountId)
                || operation.ManagedEventInstanceId != null
                    && dbContext.ManagedEventInstances.Any(instance =>
                        instance.Id == operation.ManagedEventInstanceId
                        && instance.CustomerAccountId == customerAccountId)
                || operation.ClientOnboardingOrderId != null
                    && dbContext.ClientOnboardingOrders.Any(order =>
                        order.Id == operation.ClientOnboardingOrderId
                        && order.CustomerAccountId == customerAccountId));
        var totalCount = await query.LongCountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(operation => operation.UpdatedAt)
            .ThenBy(operation => operation.Id)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);
        return new(items, page.PageNumber, page.PageSize, totalCount);
    }

    private IQueryable<Guid?> ActiveOperationDeploymentIds() =>
        from operation in ActiveLogicalOperations()
        join managedInstance in dbContext.ManagedEventInstances
            on operation.ManagedEventInstanceId equals managedInstance.Id into managedInstances
        from managedInstance in managedInstances.DefaultIfEmpty()
        join onboardingOrder in dbContext.ClientOnboardingOrders
            on operation.ClientOnboardingOrderId equals onboardingOrder.Id into onboardingOrders
        from onboardingOrder in onboardingOrders.DefaultIfEmpty()
        join onboardingTarget in dbContext.ManagedEventInstances
            on onboardingOrder.TargetManagedInstanceId equals onboardingTarget.Id into onboardingTargets
        from onboardingTarget in onboardingTargets.DefaultIfEmpty()
        select operation.DeploymentId
            ?? managedInstance.DeploymentId
            ?? onboardingOrder.DedicatedDeploymentId
            ?? onboardingTarget.DeploymentId;

    private IQueryable<ProvisioningOperation> ActiveLogicalOperations() =>
        dbContext.ProvisioningOperations.Where(operation =>
            (operation.Status == ProvisioningOperationStatus.Pending
                || operation.Status == ProvisioningOperationStatus.Running)
            && !dbContext.ClientOnboardingOrders.Any(order =>
                order.EventDeploymentProvisioningOperationId == operation.Id
                && order.CurrentOperationId != null
                && dbContext.ProvisioningOperations.Any(parent =>
                    parent.Id == order.CurrentOperationId
                    && parent.ClientOnboardingOrderId == order.Id
                    && (parent.Status == ProvisioningOperationStatus.Pending
                        || parent.Status == ProvisioningOperationStatus.Running))));

    public Task<ProvisioningOperation?> GetByIdempotencyRecordIdAsync(
        Guid idempotencyRecordId,
        CancellationToken cancellationToken) =>
        dbContext.ProvisioningOperations
            .Include(entity => entity.Attempts)
            .SingleOrDefaultAsync(
                entity => entity.IdempotencyRecordId == idempotencyRecordId,
                cancellationToken);

    public Task<ProvisioningOperation?> GetByDeploymentRevisionAsync(
        Guid deploymentId,
        long approvedRevision,
        CancellationToken cancellationToken) =>
        dbContext.ProvisioningOperations
            .Include(entity => entity.Attempts)
            .SingleOrDefaultAsync(
                entity => entity.DeploymentId == deploymentId
                    && entity.Kind == ProvisioningOperationKind.Provision
                    && entity.ApprovedRevision == approvedRevision,
                cancellationToken);

    public Task<ProvisioningOperation?> GetLatestDirectByDeploymentAsync(
        Guid deploymentId,
        CancellationToken cancellationToken) =>
        dbContext.ProvisioningOperations
            .Include(entity => entity.Attempts)
            .Where(entity => entity.DeploymentId == deploymentId
                && entity.ManagedEventInstanceId == null
                && entity.ClientOnboardingOrderId == null
                && entity.Kind == ProvisioningOperationKind.Provision
                && entity.IdempotencyRecordId != null)
            .OrderByDescending(entity => entity.CreatedAt)
            .ThenByDescending(entity => entity.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<ProvisioningOperation?> GetActiveByManagedInstanceAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken) =>
        dbContext.ProvisioningOperations
            .Include(entity => entity.Attempts)
            .SingleOrDefaultAsync(
                entity => entity.ManagedEventInstanceId == managedEventInstanceId
                    && (entity.Status == ProvisioningOperationStatus.Pending
                        || entity.Status == ProvisioningOperationStatus.Running),
                cancellationToken);

    public Task<ProvisioningOperation?> GetLatestManagedInstanceLifecycleAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken) =>
        dbContext.ProvisioningOperations
            .Include(entity => entity.Attempts)
            .Where(entity => entity.ManagedEventInstanceId == managedEventInstanceId
                && (entity.Kind == ProvisioningOperationKind.Restart
                    || entity.Kind == ProvisioningOperationKind.Redeploy))
            .OrderByDescending(entity => entity.CreatedAt)
            .ThenByDescending(entity => entity.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<ProvisioningOperation?> GetActiveByClientOnboardingOrderAsync(
        Guid clientOnboardingOrderId,
        CancellationToken cancellationToken) =>
        dbContext.ProvisioningOperations
            .Include(entity => entity.Attempts)
            .SingleOrDefaultAsync(
                entity => entity.ClientOnboardingOrderId == clientOnboardingOrderId
                    && (entity.Status == ProvisioningOperationStatus.Pending
                        || entity.Status == ProvisioningOperationStatus.Running),
                cancellationToken);

    public Task<PaginatedResult<ProvisioningOperation>> ListAsync(
        IQuerySpecification<ProvisioningOperation> specification,
        CancellationToken cancellationToken) =>
        dbContext.ProvisioningOperations.AsNoTracking().ToPageAsync(specification, cancellationToken);

    public async Task AddAsync(ProvisioningOperation operation, CancellationToken cancellationToken) =>
        await dbContext.ProvisioningOperations.AddAsync(operation, cancellationToken);

}
