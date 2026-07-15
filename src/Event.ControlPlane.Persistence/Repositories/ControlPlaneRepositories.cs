// ABOUTME: Implements Control Plane Application persistence ports with entity-returning EF Core repositories.
// ABOUTME: Keeps reads specification-driven and no-tracking while command lookups remain aggregate-tracked.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Messaging;
using Event.ControlPlane.Domain.Observability;
using Event.ControlPlane.Domain.Operations;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Registration;
using Event.ControlPlane.Domain.Support;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using Event.ControlPlane.Domain.Webhooks;
using Event.ControlPlane.Persistence.Configurations;
using Npgsql;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class ControlPlaneRepositories(ControlPlaneDbContext dbContext) :
    IPartnerAccountRepository,
    IOperatorAccountRepository,
    IControlPlaneInitializationRepository,
    IBootstrapProofRepository,
    ICustomerAccountRepository,
    IInfrastructureConnectionRepository,
    IEventDeploymentRepository,
    IEventDeploymentRevisionRepository,
    IManagedEventInstanceRepository,
    ICustomerProvisioningProfileRevisionRepository,
    IClientOnboardingOrderRepository,
    IClientOnboardingTenantPreviewRepository,
    IClientOnboardingDedicatedPreviewRepository,
    IManagedTenantBindingRepository,
    IPartnerWebhookApplicationRepository,
    IOutboundWebhookPublicationRepository,
    IManagedInstanceProviderResourceBindingRepository,
    IProvisioningOperationRepository,
    IDeploymentProviderResourceRepository,
    IRegistrationChallengeRepository,
    IMachineCredentialMetadataRepository,
    ISupportGrantRepository,
    IAuditEntryRepository,
    ICommercialAttributionRepository,
    IOutboxRepository,
    IIdempotencyRepository,
    IInstanceSnapshotRepository,
    IBackupSnapshotRepository,
    IProviderReconciliationSnapshotRepository,
    IIncidentRepository,
    IAuditWriter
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
        return tracked;
    }

    public Task<PartnerAccount?> GetActiveAsync(CancellationToken cancellationToken) =>
        dbContext.PartnerAccounts.SingleOrDefaultAsync(
            entity => entity.Status == AccountStatus.Active,
            cancellationToken);

    public async Task AddAsync(PartnerAccount partnerAccount, CancellationToken cancellationToken) =>
        await dbContext.PartnerAccounts.AddAsync(partnerAccount, cancellationToken);

    async Task IOperatorAccountRepository.AcquireSubjectLockAsync(
        string keycloakSubject,
        CancellationToken cancellationToken)
    {
        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Operator subject locks require an active database transaction.");
        }

        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({keycloakSubject}, {0x43504F5045524154L}))",
            cancellationToken);
    }

    Task<OperatorAccount?> IOperatorAccountRepository.GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        dbContext.OperatorAccounts
            .Include(entity => entity.RoleAssignments)
            .SingleOrDefaultAsync(entity => entity.Id == id, cancellationToken);

    Task<OperatorAccount?> IOperatorAccountRepository.GetByKeycloakSubjectAsync(
        string keycloakSubject,
        CancellationToken cancellationToken) =>
        dbContext.OperatorAccounts
            .AsNoTracking()
            .Include(entity => entity.RoleAssignments)
            .SingleOrDefaultAsync(
                entity => entity.KeycloakSubject == keycloakSubject,
                cancellationToken);

    Task<bool> IOperatorAccountRepository.HasActiveOwnerAsync(CancellationToken cancellationToken) =>
        dbContext.OperatorAccounts
            .AsNoTracking()
            .AnyAsync(
                entity => entity.Status == OperatorAccountStatus.Active
                    && entity.RoleAssignments.Any(assignment => assignment.Role == OperatorRole.Owner),
                cancellationToken);

    Task<bool> IOperatorAccountRepository.HasActiveOwnerOtherThanAsync(
        Guid operatorAccountId,
        CancellationToken cancellationToken) =>
        dbContext.OperatorAccounts
            .AsNoTracking()
            .AnyAsync(
                entity => entity.Id != operatorAccountId
                    && entity.Status == OperatorAccountStatus.Active
                    && entity.RoleAssignments.Any(assignment => assignment.Role == OperatorRole.Owner),
                cancellationToken);

    Task<PaginatedResult<OperatorAccount>> IOperatorAccountRepository.ListAsync(
        IQuerySpecification<OperatorAccount> specification,
        CancellationToken cancellationToken) =>
        dbContext.OperatorAccounts
            .AsNoTracking()
            .Include(entity => entity.RoleAssignments)
            .ToPageAsync(specification, cancellationToken);

    async Task IOperatorAccountRepository.AddAsync(
        OperatorAccount operatorAccount,
        CancellationToken cancellationToken) =>
        await dbContext.OperatorAccounts.AddAsync(operatorAccount, cancellationToken);

    Task<ControlPlaneInitialization?> IControlPlaneInitializationRepository.GetAsync(
        CancellationToken cancellationToken) =>
        dbContext.ControlPlaneInitialization
            .AsNoTracking()
            .SingleOrDefaultAsync(
                entity => entity.Id == ControlPlaneInitialization.SingletonId,
                cancellationToken);

    async Task<ControlPlaneInitialization> IControlPlaneInitializationRepository.GetForUpdateAsync(
        CancellationToken cancellationToken)
    {
        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "The Control Plane initialization lock requires an active database transaction.");
        }

        return await dbContext.ControlPlaneInitialization
            .FromSqlRaw(
                "SELECT control_plane_initialization.*, xmin FROM control_plane_initialization WHERE id = {0} FOR UPDATE",
                ControlPlaneInitialization.SingletonId)
            .SingleAsync(cancellationToken);
    }

    async Task<BootstrapProof?> IBootstrapProofRepository.GetByHashForUpdateAsync(
        byte[] proofHash,
        CancellationToken cancellationToken)
    {
        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "Bootstrap proof locks require an active database transaction.");
        }

        return await dbContext.BootstrapProofs
            .FromSqlInterpolated(
                $"SELECT * FROM bootstrap_proofs WHERE proof_hash = {proofHash} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);
    }

    async Task IBootstrapProofRepository.AddAsync(
        BootstrapProof proof,
        CancellationToken cancellationToken) =>
        await dbContext.BootstrapProofs.AddAsync(proof, cancellationToken);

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
        try
        {
            await dbContext.CustomerAccounts.AddAsync(customerAccount, cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (IsCustomerExternalReferenceConflict(exception))
        {
            dbContext.Entry(customerAccount).State = EntityState.Detached;
            return false;
        }
    }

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

    public Task<EventDeploymentRevision?> GetAsync(
        Guid deploymentId,
        long revision,
        CancellationToken cancellationToken) =>
        dbContext.EventDeploymentRevisions.SingleOrDefaultAsync(
            entity => entity.DeploymentId == deploymentId && entity.Revision == revision,
            cancellationToken);

    public async Task<EventDeploymentRevision?> ReloadAsync(
        Guid deploymentId,
        long revision,
        CancellationToken cancellationToken)
    {
        var tracked = dbContext.EventDeploymentRevisions.Local.SingleOrDefault(entity =>
            entity.DeploymentId == deploymentId && entity.Revision == revision);
        if (tracked is null)
        {
            return await dbContext.EventDeploymentRevisions.SingleOrDefaultAsync(entity =>
                entity.DeploymentId == deploymentId && entity.Revision == revision,
                cancellationToken);
        }

        await dbContext.Entry(tracked).ReloadAsync(cancellationToken);
        return tracked;
    }

    public Task<EventDeploymentRevision?> GetLatestAsync(
        Guid deploymentId,
        CancellationToken cancellationToken) =>
        dbContext.EventDeploymentRevisions
            .Where(entity => entity.DeploymentId == deploymentId)
            .OrderByDescending(entity => entity.Revision)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddAsync(
        EventDeploymentRevision revision,
        CancellationToken cancellationToken) =>
        await dbContext.EventDeploymentRevisions.AddAsync(revision, cancellationToken);

    Task<ManagedEventInstance?> IManagedEventInstanceRepository.GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        dbContext.ManagedEventInstances.SingleOrDefaultAsync(entity => entity.Id == id, cancellationToken);

    async Task<ManagedEventInstance?> IManagedEventInstanceRepository.ReloadAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var tracked = dbContext.ManagedEventInstances.Local.SingleOrDefault(entity => entity.Id == id);
        if (tracked is null)
        {
            return await dbContext.ManagedEventInstances.SingleOrDefaultAsync(
                entity => entity.Id == id,
                cancellationToken);
        }

        await dbContext.Entry(tracked).ReloadAsync(cancellationToken);
        return tracked;
    }

    public Task<int> CountByCustomerAsync(
        Guid customerAccountId,
        CancellationToken cancellationToken) =>
        dbContext.ManagedEventInstances.CountAsync(
            entity => entity.CustomerAccountId == customerAccountId,
            cancellationToken);

    public Task<int> CountActiveByCustomerAsync(
        Guid customerAccountId,
        CancellationToken cancellationToken) =>
        dbContext.ManagedEventInstances.CountAsync(
            entity => entity.CustomerAccountId == customerAccountId
                && entity.RegistrationState != InstanceRegistrationState.Revoked,
            cancellationToken);

    public Task<ManagedEventInstance?> GetByDeploymentIdAsync(Guid deploymentId, CancellationToken cancellationToken) =>
        dbContext.ManagedEventInstances.SingleOrDefaultAsync(
            entity => entity.DeploymentId == deploymentId,
            cancellationToken);

    public Task<ManagedEventInstance?> GetByPublicEndpointAsync(
        Uri publicEndpoint,
        CancellationToken cancellationToken) =>
        dbContext.ManagedEventInstances.SingleOrDefaultAsync(
            entity => entity.PublicEndpoint == publicEndpoint,
            cancellationToken);

    public Task<PaginatedResult<ManagedEventInstance>> ListAsync(
        IQuerySpecification<ManagedEventInstance> specification,
        CancellationToken cancellationToken) =>
        dbContext.ManagedEventInstances.AsNoTracking().ToPageAsync(specification, cancellationToken);

    public async Task AddAsync(ManagedEventInstance instance, CancellationToken cancellationToken) =>
        await dbContext.ManagedEventInstances.AddAsync(instance, cancellationToken);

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
        try
        {
            await dbContext.CustomerProvisioningProfileRevisions.AddAsync(revision, cancellationToken);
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

    public async Task<IReadOnlyList<ManagedInstanceProviderResourceBinding>> ListByInstanceAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken) =>
        await dbContext.ManagedInstanceProviderResourceBindings
            .AsNoTracking()
            .Where(entity => entity.ManagedEventInstanceId == managedEventInstanceId)
            .OrderBy(entity => entity.Kind)
            .ThenBy(entity => entity.Role)
            .ToListAsync(cancellationToken);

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
        try
        {
            await dbContext.ClientOnboardingOrders.AddAsync(order, cancellationToken);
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

    Task<ClientOnboardingTenantPreview?> IClientOnboardingTenantPreviewRepository.GetAsync(
        Guid partnerAccountId,
        Guid previewId,
        CancellationToken cancellationToken) =>
        dbContext.ClientOnboardingTenantPreviews
            .AsNoTracking()
            .SingleOrDefaultAsync(
                entity => entity.Id == previewId && entity.PartnerAccountId == partnerAccountId,
                cancellationToken);

    public async Task AddAsync(
        ClientOnboardingTenantPreview preview,
        CancellationToken cancellationToken) =>
        await dbContext.ClientOnboardingTenantPreviews.AddAsync(preview, cancellationToken);

    Task<ClientOnboardingDedicatedPreview?> IClientOnboardingDedicatedPreviewRepository.GetAsync(
        Guid partnerAccountId,
        Guid previewId,
        CancellationToken cancellationToken) =>
        dbContext.ClientOnboardingDedicatedPreviews
            .AsNoTracking()
            .SingleOrDefaultAsync(
                entity => entity.Id == previewId && entity.PartnerAccountId == partnerAccountId,
                cancellationToken);

    public async Task AddAsync(
        ClientOnboardingDedicatedPreview preview,
        CancellationToken cancellationToken) =>
        await dbContext.ClientOnboardingDedicatedPreviews.AddAsync(preview, cancellationToken);

    Task<ManagedTenantBinding?> IManagedTenantBindingRepository.GetAsync(
        Guid partnerAccountId,
        Guid bindingId,
        CancellationToken cancellationToken) =>
        dbContext.ManagedTenantBindings.AsNoTracking().SingleOrDefaultAsync(
            entity => entity.Id == bindingId && entity.PartnerAccountId == partnerAccountId,
            cancellationToken);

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

    Task<ManagedTenantBinding?> IManagedTenantBindingRepository.GetByProvisioningOperationAsync(
        Guid provisioningOperationId,
        CancellationToken cancellationToken) =>
        dbContext.ManagedTenantBindings.SingleOrDefaultAsync(
            entity => entity.ProvisioningOperationId == provisioningOperationId,
            cancellationToken);

    public async Task AddAsync(
        ManagedTenantBinding binding,
        CancellationToken cancellationToken) =>
        await dbContext.ManagedTenantBindings.AddAsync(binding, cancellationToken);

    public Task<PartnerWebhookApplication?> GetByPartnerAccountIdAsync(
        Guid partnerAccountId,
        CancellationToken cancellationToken) =>
        dbContext.PartnerWebhookApplications.SingleOrDefaultAsync(
            application => application.PartnerAccountId == partnerAccountId,
            cancellationToken);

    public Task<PartnerWebhookApplication?> GetByProviderReferenceAsync(
        string providerApplicationReference,
        CancellationToken cancellationToken) =>
        dbContext.PartnerWebhookApplications.SingleOrDefaultAsync(
            application => application.ProviderApplicationReference == providerApplicationReference,
            cancellationToken);

    public async Task AddAsync(
        PartnerWebhookApplication application,
        CancellationToken cancellationToken) =>
        await dbContext.PartnerWebhookApplications.AddAsync(application, cancellationToken);

    Task<OutboundWebhookPublication?> IOutboundWebhookPublicationRepository.GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var local = dbContext.OutboundWebhookPublications.Local.SingleOrDefault(
            publication => publication.Id == id);
        return local is null
            ? dbContext.OutboundWebhookPublications.SingleOrDefaultAsync(
                publication => publication.Id == id,
                cancellationToken)
            : Task.FromResult<OutboundWebhookPublication?>(local);
    }

    public Task<OutboundWebhookPublication?> GetByIdempotencyKeyAsync(
        string ownerType,
        Guid ownerId,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var local = dbContext.OutboundWebhookPublications.Local.SingleOrDefault(
            publication => publication.OwnerType == ownerType
                && publication.OwnerId == ownerId
                && publication.IdempotencyKey == idempotencyKey);
        return local is null
            ? dbContext.OutboundWebhookPublications.SingleOrDefaultAsync(
                publication => publication.OwnerType == ownerType
                    && publication.OwnerId == ownerId
                    && publication.IdempotencyKey == idempotencyKey,
                cancellationToken)
            : Task.FromResult<OutboundWebhookPublication?>(local);
    }

    public Task<byte[]?> GetCanonicalPayloadAsync(Guid id, CancellationToken cancellationToken)
    {
        var local = dbContext.OutboundWebhookPublications.Local.SingleOrDefault(
            publication => publication.Id == id);
        return local is null
            ? dbContext.OutboundWebhookPublications
                .AsNoTracking()
                .Where(publication => publication.Id == id)
                .Select(publication => EF.Property<byte[]>(
                    publication,
                    OutboundWebhookPublicationConfiguration.CanonicalPayloadPropertyName))
                .SingleOrDefaultAsync(cancellationToken)!
            : Task.FromResult<byte[]?>(dbContext.Entry(local)
                .Property<byte[]>(OutboundWebhookPublicationConfiguration.CanonicalPayloadPropertyName)
                .CurrentValue);
    }

    async Task<IReadOnlyList<OutboundWebhookPublication>>
        IOutboundWebhookPublicationRepository.ListDueAsync(
            DateTimeOffset dueAt,
            int maximumCount,
            CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumCount);
        return await dbContext.OutboundWebhookPublications
            .AsNoTracking()
            .Where(publication => publication.Status == OutboundWebhookPublicationStatus.Pending
                || publication.Status == OutboundWebhookPublicationStatus.RetryScheduled
                    && publication.NextAttemptAt <= dueAt
                || publication.Status == OutboundWebhookPublicationStatus.Claimed
                    && publication.ClaimExpiresAt <= dueAt)
            .OrderBy(publication => publication.CreatedAt)
            .Take(maximumCount)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<OutboundWebhookPublication>> ListAmbiguousDueAsync(
        DateTimeOffset dueAt,
        int maximumCount,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumCount);
        return await dbContext.OutboundWebhookPublications
            .AsNoTracking()
            .Where(publication => publication.Status == OutboundWebhookPublicationStatus.Ambiguous
                && publication.NextAttemptAt <= dueAt)
            .OrderBy(publication => publication.NextAttemptAt)
            .ThenBy(publication => publication.CreatedAt)
            .Take(maximumCount)
            .ToListAsync(cancellationToken);
    }

    async Task<OutboundWebhookPublication?> IOutboundWebhookPublicationRepository.TryClaimAsync(
        Guid id,
        string claimOwner,
        DateTimeOffset claimedAt,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken)
    {
        var publication = await dbContext.OutboundWebhookPublications.SingleOrDefaultAsync(
            candidate => candidate.Id == id,
            cancellationToken);
        if (publication is null || !publication.TryClaim(claimOwner, claimedAt, leaseDuration))
        {
            return null;
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return publication;
        }
        catch (DbUpdateConcurrencyException)
        {
            dbContext.Entry(publication).State = EntityState.Detached;
            return null;
        }
    }

    public async Task AddAsync(
        OutboundWebhookPublication publication,
        ReadOnlyMemory<byte> canonicalPayload,
        CancellationToken cancellationToken)
    {
        var payload = canonicalPayload.ToArray();
        var payloadHash = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
        if (payload.Length != publication.PayloadLength
            || !string.Equals(payloadHash, publication.PayloadHash, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "Canonical payload bytes do not match the publication fingerprint.",
                nameof(canonicalPayload));
        }

        var entry = await dbContext.OutboundWebhookPublications.AddAsync(
            publication,
            cancellationToken);
        entry.Property<byte[]>(OutboundWebhookPublicationConfiguration.CanonicalPayloadPropertyName)
            .CurrentValue = payload;
    }

    public async Task AddAsync(
        ManagedInstanceProviderResourceBinding binding,
        CancellationToken cancellationToken) =>
        await dbContext.ManagedInstanceProviderResourceBindings.AddAsync(binding, cancellationToken);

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

    public Task<DeploymentProviderResource?> GetAsync(
        Guid deploymentId,
        DeploymentProviderResourceKind kind,
        string logicalKey,
        CancellationToken cancellationToken) =>
        dbContext.DeploymentProviderResources.SingleOrDefaultAsync(
            entity => entity.DeploymentId == deploymentId
                && entity.Kind == kind
                && entity.LogicalKey == logicalKey,
            cancellationToken);

    public async Task<IReadOnlyList<DeploymentProviderResource>> ListByDeploymentAsync(
        Guid deploymentId,
        CancellationToken cancellationToken) =>
        await dbContext.DeploymentProviderResources
            .AsNoTracking()
            .Where(entity => entity.DeploymentId == deploymentId)
            .OrderBy(entity => entity.Kind)
            .ThenBy(entity => entity.LogicalKey)
            .ToListAsync(cancellationToken);

    public async Task AddAsync(
        DeploymentProviderResource resource,
        CancellationToken cancellationToken) =>
        await dbContext.DeploymentProviderResources.AddAsync(resource, cancellationToken);

    public Task<RegistrationChallenge?> GetActiveByInstanceIdAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken) =>
        dbContext.RegistrationChallenges.SingleOrDefaultAsync(
            entity => entity.ManagedEventInstanceId == managedEventInstanceId
                && entity.Status == RegistrationChallengeStatus.Active,
            cancellationToken);

    Task<RegistrationChallenge?> IRegistrationChallengeRepository.GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        dbContext.RegistrationChallenges.SingleOrDefaultAsync(
            entity => entity.Id == id,
            cancellationToken);

    public async Task<IReadOnlyList<RegistrationChallenge>> ListCleanupDueAsync(
        DateTimeOffset dueAt,
        int maximumCount,
        CancellationToken cancellationToken) =>
        await dbContext.RegistrationChallenges
            .AsNoTracking()
            .Where(entity =>
                (entity.CleanupState == RegistrationChallengeCleanupState.Pending
                    && entity.NextCleanupAttemptAt <= dueAt)
                || (entity.CleanupState == RegistrationChallengeCleanupState.NotRequired
                    && ((entity.Status == RegistrationChallengeStatus.Active
                            && entity.ExpiresAt <= dueAt)
                        || entity.Status == RegistrationChallengeStatus.Consumed
                        || entity.Status == RegistrationChallengeStatus.Expired
                        || entity.Status == RegistrationChallengeStatus.AttemptsExhausted)))
            .OrderBy(entity => entity.NextCleanupAttemptAt ?? entity.ExpiresAt)
            .ThenBy(entity => entity.Id)
            .Take(maximumCount)
            .ToListAsync(cancellationToken);

    public async Task AddAsync(RegistrationChallenge challenge, CancellationToken cancellationToken) =>
        await dbContext.RegistrationChallenges.AddAsync(challenge, cancellationToken);

    Task<MachineCredentialMetadata?> IMachineCredentialMetadataRepository.GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        dbContext.MachineCredentialMetadata.SingleOrDefaultAsync(entity => entity.Id == id, cancellationToken);

    public Task<MachineCredentialMetadata?> GetActiveByDirectionAsync(
        Guid managedEventInstanceId,
        MachineCredentialDirection direction,
        DateTimeOffset activeAt,
        CancellationToken cancellationToken) =>
        dbContext.MachineCredentialMetadata
            .AsNoTracking()
            .SingleOrDefaultAsync(
                entity => entity.ManagedEventInstanceId == managedEventInstanceId
                    && entity.Direction == direction
                    && entity.Status == MachineCredentialStatus.Active
                    && entity.ExpiresAt > activeAt,
                cancellationToken);

    public async Task<IReadOnlyList<MachineCredentialMetadata>> ListByInstanceIdAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken) =>
        await dbContext.MachineCredentialMetadata
            .AsNoTracking()
            .Where(entity => entity.ManagedEventInstanceId == managedEventInstanceId)
            .OrderBy(entity => entity.CreatedAt)
            .ToListAsync(cancellationToken);

    public async Task AddAsync(MachineCredentialMetadata credential, CancellationToken cancellationToken) =>
        await dbContext.MachineCredentialMetadata.AddAsync(credential, cancellationToken);

    Task<SupportGrant?> ISupportGrantRepository.GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.SupportGrants.SingleOrDefaultAsync(entity => entity.Id == id, cancellationToken);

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

    public Task<PaginatedResult<AuditEntry>> ListAsync(
        IQuerySpecification<AuditEntry> specification,
        CancellationToken cancellationToken) =>
        dbContext.AuditEntries.AsNoTracking().ToPageAsync(specification, cancellationToken);

    public async Task AddAsync(AuditEntry auditEntry, CancellationToken cancellationToken) =>
        await dbContext.AuditEntries.AddAsync(auditEntry, cancellationToken);

    public async Task AppendAsync(AuditEntry auditEntry, CancellationToken cancellationToken)
    {
        var partner = await dbContext.PartnerAccounts.SingleOrDefaultAsync(
            entity => entity.Status == AccountStatus.Active,
            cancellationToken)
            ?? throw new InvalidOperationException("Audit evidence requires one active partner account.");
        var attribution = await ResolveAuditAttributionAsync(
            auditEntry,
            partner.Id,
            cancellationToken);
        auditEntry.Attribute(partner.Id, attribution.CustomerAccountId, attribution.DeploymentId);
        await AddAsync(auditEntry, cancellationToken);
    }

    private async Task<AuditAttribution> ResolveAuditAttributionAsync(
        AuditEntry auditEntry,
        Guid partnerAccountId,
        CancellationToken cancellationToken)
    {
        var customerAccountId = MetadataId(auditEntry, "customerAccountId");
        var deploymentId = MetadataId(auditEntry, "deploymentId");
        var resourceId = Guid.TryParse(auditEntry.ResourceId, out var parsed) && parsed.Version == 7
            ? parsed
            : (Guid?)null;
        switch (auditEntry.ResourceType)
        {
            case "partner-account":
                if (resourceId != partnerAccountId)
                {
                    throw new InvalidOperationException("The audit partner resource is inconsistent.");
                }

                break;
            case "customer-account" when resourceId is { } id:
                customerAccountId = id;
                break;
            case "event-deployment" when resourceId is { } id:
                deploymentId = id;
                break;
            case "managed-event-instance" when resourceId is { } id:
                var instance = await dbContext.ManagedEventInstances
                    .AsNoTracking()
                    .SingleOrDefaultAsync(entity => entity.Id == id, cancellationToken)
                    ?? throw new InvalidOperationException("The audit managed instance was not found.");
                customerAccountId = instance.CustomerAccountId;
                deploymentId = instance.DeploymentId;
                break;
            case "provisioning-operation" when resourceId is { } id:
                var operation = await dbContext.ProvisioningOperations
                    .AsNoTracking()
                    .SingleOrDefaultAsync(entity => entity.Id == id, cancellationToken)
                    ?? throw new InvalidOperationException("The audit provisioning operation was not found.");
                if (operation.DeploymentId is { } operationDeploymentId)
                {
                    deploymentId = operationDeploymentId;
                }
                else if (operation.ManagedEventInstanceId is { } managedInstanceId)
                {
                    var target = await dbContext.ManagedEventInstances
                        .AsNoTracking()
                        .SingleAsync(entity => entity.Id == managedInstanceId, cancellationToken);
                    customerAccountId = target.CustomerAccountId;
                    deploymentId = target.DeploymentId;
                }
                else if (operation.ClientOnboardingOrderId is { } onboardingOrderId)
                {
                    var operationOrder = await dbContext.ClientOnboardingOrders
                        .AsNoTracking()
                        .SingleAsync(entity => entity.Id == onboardingOrderId, cancellationToken);
                    customerAccountId = operationOrder.CustomerAccountId;
                    deploymentId = await ResolveOnboardingDeploymentAsync(
                        operationOrder,
                        cancellationToken);
                }

                break;
            case "client-onboarding-order" when resourceId is { } id:
                var resourceOrder = await dbContext.ClientOnboardingOrders
                    .AsNoTracking()
                    .SingleAsync(entity => entity.Id == id, cancellationToken);
                customerAccountId = resourceOrder.CustomerAccountId;
                deploymentId = await ResolveOnboardingDeploymentAsync(
                    resourceOrder,
                    cancellationToken);
                break;
            case "support-grant" when resourceId is { } id:
                var grant = await dbContext.SupportGrants
                    .AsNoTracking()
                    .SingleAsync(entity => entity.Id == id, cancellationToken);
                customerAccountId = grant.CustomerAccountId;
                var grantInstance = await dbContext.ManagedEventInstances
                    .AsNoTracking()
                    .SingleAsync(entity => entity.Id == grant.ManagedEventInstanceId, cancellationToken);
                deploymentId = grantInstance.DeploymentId;
                break;
            case "customer-provisioning-profile" when resourceId is { } id:
                var profile = await dbContext.CustomerProvisioningProfileRevisions
                    .AsNoTracking()
                    .SingleAsync(entity => entity.Id == id, cancellationToken);
                customerAccountId = profile.CustomerAccountId;
                break;
            case "registration-challenge" when resourceId is { } id:
                var challenge = await dbContext.RegistrationChallenges
                    .AsNoTracking()
                    .SingleAsync(entity => entity.Id == id, cancellationToken);
                var challengeInstance = await dbContext.ManagedEventInstances
                    .AsNoTracking()
                    .SingleAsync(
                        entity => entity.Id == challenge.ManagedEventInstanceId,
                        cancellationToken);
                customerAccountId = challengeInstance.CustomerAccountId;
                deploymentId = challenge.DeploymentId;
                break;
        }

        EventDeployment? deployment = null;
        if (deploymentId is { } exactDeploymentId)
        {
            deployment = await dbContext.EventDeployments
                .AsNoTracking()
                .SingleOrDefaultAsync(entity => entity.Id == exactDeploymentId, cancellationToken)
                ?? throw new InvalidOperationException("The audit deployment attribution was not found.");
            customerAccountId ??= deployment.CustomerAccountId;
            if (customerAccountId != deployment.CustomerAccountId)
            {
                throw new InvalidOperationException("The audit customer and deployment attribution disagree.");
            }
        }

        if (customerAccountId is { } exactCustomerAccountId)
        {
            var customer = await dbContext.CustomerAccounts
                .AsNoTracking()
                .SingleOrDefaultAsync(entity => entity.Id == exactCustomerAccountId, cancellationToken);
            if (customer is null || customer.PartnerAccountId != partnerAccountId)
            {
                throw new InvalidOperationException("The audit customer attribution is outside the active partner.");
            }
        }

        return new AuditAttribution(customerAccountId, deployment?.Id);
    }

    private async Task<Guid?> ResolveOnboardingDeploymentAsync(
        ClientOnboardingOrder order,
        CancellationToken cancellationToken)
    {
        if (order.DedicatedDeploymentId is { } dedicatedDeploymentId)
        {
            return dedicatedDeploymentId;
        }

        if (order.TargetManagedInstanceId is not { } targetManagedInstanceId)
        {
            return null;
        }

        var target = await dbContext.ManagedEventInstances
            .AsNoTracking()
            .SingleAsync(entity => entity.Id == targetManagedInstanceId, cancellationToken);
        if (target.CustomerAccountId != order.CustomerAccountId)
        {
            throw new InvalidOperationException(
                "The audit onboarding target and customer attribution disagree.");
        }

        return target.DeploymentId;
    }

    private static Guid? MetadataId(AuditEntry entry, string key) =>
        entry.Metadata.TryGetValue(key, out var value)
            && Guid.TryParse(value, out var id)
            && id.Version == 7
                ? id
                : null;

    private sealed record AuditAttribution(Guid? CustomerAccountId, Guid? DeploymentId);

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

    Task<OutboxMessage?> IOutboxRepository.GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.OutboxMessages.SingleOrDefaultAsync(entity => entity.Id == id, cancellationToken);

    public async Task<IReadOnlyList<OutboxMessage>> ListDueAsync(
        DateTimeOffset dueAt,
        int maximumCount,
        CancellationToken cancellationToken)
    {
        if (maximumCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumCount));
        }

        return await dbContext.OutboxMessages
            .AsNoTracking()
            .Where(entity =>
                entity.Status == OutboxMessageStatus.Pending
                || (entity.Status == OutboxMessageStatus.Failed
                    && (entity.NextRetryAt == null || entity.NextRetryAt <= dueAt))
                || (entity.Status == OutboxMessageStatus.Processing
                    && entity.ClaimExpiresAt <= dueAt))
            .OrderBy(entity => entity.CreatedAt)
            .Take(maximumCount)
            .ToListAsync(cancellationToken);
    }

    public async Task<OutboxMessage?> TryMarkAsProcessingAsync(
        Guid id,
        string claimOwner,
        DateTimeOffset processingAt,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken)
    {
        var message = await dbContext.OutboxMessages.SingleOrDefaultAsync(
            entity => entity.Id == id
                && (entity.Status == OutboxMessageStatus.Pending
                    || entity.Status == OutboxMessageStatus.Failed
                    || entity.Status == OutboxMessageStatus.Processing),
            cancellationToken);
        if (message is null
            || !message.TryMarkAsProcessing(claimOwner, processingAt, leaseDuration))
        {
            return null;
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return message;
        }
        catch (DbUpdateConcurrencyException)
        {
            dbContext.Entry(message).State = EntityState.Detached;
            return null;
        }
    }

    public async Task<bool> MarkCompletedAsync(
        Guid id,
        string claimOwner,
        DateTimeOffset completedAt,
        CancellationToken cancellationToken)
    {
        var message = await dbContext.OutboxMessages.SingleOrDefaultAsync(
            entity => entity.Id == id && entity.Status == OutboxMessageStatus.Processing,
            cancellationToken);
        if (message is null)
        {
            return false;
        }

        message.MarkCompleted(claimOwner, completedAt);
        return await SaveRaceAsync(cancellationToken);
    }

    public async Task<bool> MarkFailedAsync(
        Guid id,
        string claimOwner,
        string redactedError,
        DateTimeOffset failedAt,
        int initialRetryDelaySeconds,
        int maxRetryDelaySeconds,
        CancellationToken cancellationToken)
    {
        var message = await dbContext.OutboxMessages.SingleOrDefaultAsync(
            entity => entity.Id == id && entity.Status == OutboxMessageStatus.Processing,
            cancellationToken);
        if (message is null)
        {
            return false;
        }

        message.MarkFailed(
            claimOwner,
            redactedError,
            failedAt,
            initialRetryDelaySeconds,
            maxRetryDelaySeconds);
        return await SaveRaceAsync(cancellationToken);
    }

    public async Task<bool> MarkDeadLetteredAsync(
        Guid id,
        string claimOwner,
        string redactedError,
        DateTimeOffset deadLetteredAt,
        CancellationToken cancellationToken)
    {
        var message = await dbContext.OutboxMessages.SingleOrDefaultAsync(
            entity => entity.Id == id && entity.Status == OutboxMessageStatus.Processing,
            cancellationToken);
        if (message is null)
        {
            return false;
        }

        message.MarkDeadLettered(claimOwner, redactedError, deadLetteredAt);
        return await SaveRaceAsync(cancellationToken);
    }

    public async Task AddAsync(OutboxMessage message, CancellationToken cancellationToken) =>
        await dbContext.OutboxMessages.AddAsync(message, cancellationToken);

    public Task<IdempotencyRecord?> GetAsync(
        string route,
        string actorId,
        string key,
        CancellationToken cancellationToken) =>
        dbContext.IdempotencyRecords.SingleOrDefaultAsync(
            entity => entity.Route == route && entity.ActorId == actorId && entity.Key == key,
            cancellationToken);

    public async Task<bool> TryAddAsync(IdempotencyRecord record, CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.IdempotencyRecords.AddAsync(record, cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            dbContext.Entry(record).State = EntityState.Detached;
            return false;
        }
    }

    public async Task<bool> CompleteAsync(
        Guid id,
        int statusCode,
        string? result,
        DateTimeOffset completedAt,
        CancellationToken cancellationToken)
    {
        var record = await dbContext.IdempotencyRecords.SingleOrDefaultAsync(
            entity => entity.Id == id && entity.Status == IdempotencyRecordStatus.InProgress,
            cancellationToken);
        if (record is null)
        {
            return false;
        }

        record.Complete(statusCode, result, completedAt);
        return await SaveRaceAsync(cancellationToken);
    }

    public async Task<bool> FailAsync(
        Guid id,
        int statusCode,
        string? result,
        DateTimeOffset completedAt,
        CancellationToken cancellationToken)
    {
        var record = await dbContext.IdempotencyRecords.SingleOrDefaultAsync(
            entity => entity.Id == id && entity.Status == IdempotencyRecordStatus.InProgress,
            cancellationToken);
        if (record is null)
        {
            return false;
        }

        record.Fail(statusCode, result, completedAt);
        return await SaveRaceAsync(cancellationToken);
    }

    Task<InstanceSnapshot?> IInstanceSnapshotRepository.GetLatestAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken) =>
        dbContext.InstanceSnapshots
            .AsNoTracking()
            .Where(entity => entity.ManagedEventInstanceId == managedEventInstanceId)
            .OrderByDescending(entity => entity.ObservedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddAsync(InstanceSnapshot snapshot, CancellationToken cancellationToken) =>
        await dbContext.InstanceSnapshots.AddAsync(snapshot, cancellationToken);

    Task<BackupSnapshot?> IBackupSnapshotRepository.GetLatestAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken) =>
        dbContext.BackupSnapshots
            .AsNoTracking()
            .Where(entity => entity.ManagedEventInstanceId == managedEventInstanceId)
            .OrderByDescending(entity => entity.ObservedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<PaginatedResult<BackupSnapshot>> ListAsync(
        IQuerySpecification<BackupSnapshot> specification,
        CancellationToken cancellationToken) =>
        dbContext.BackupSnapshots.AsNoTracking().ToPageAsync(specification, cancellationToken);

    public async Task AddAsync(BackupSnapshot snapshot, CancellationToken cancellationToken) =>
        await dbContext.BackupSnapshots.AddAsync(snapshot, cancellationToken);

    public async Task AcquireMutationLockAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken)
    {
        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "Provider reconciliation mutation locks require an active database transaction.");
        }

        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({managedEventInstanceId.ToString("D")}, {0x43505245434F4E43L}))",
            cancellationToken);
    }

    Task<ProviderReconciliationSnapshot?> IProviderReconciliationSnapshotRepository.GetLatestAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken) =>
        dbContext.ProviderReconciliationSnapshots
            .AsNoTracking()
            .Where(entity => entity.ManagedEventInstanceId == managedEventInstanceId)
            .OrderByDescending(entity => entity.ObservedAt)
            .ThenByDescending(entity => entity.Id)
            .FirstOrDefaultAsync(cancellationToken);

    Task<ProviderReconciliationSnapshot?>
        IProviderReconciliationSnapshotRepository.GetInObservationBucketAsync(
            Guid managedEventInstanceId,
            string materialHash,
            long observationBucket,
            CancellationToken cancellationToken) =>
        dbContext.ProviderReconciliationSnapshots
            .AsNoTracking()
            .SingleOrDefaultAsync(
                entity => entity.ManagedEventInstanceId == managedEventInstanceId
                    && entity.MaterialHash == materialHash
                    && entity.ObservationBucket == observationBucket,
                cancellationToken);

    public async Task<IReadOnlyList<ProviderReconciliationSnapshot>> ListLatestAsync(
        Guid managedEventInstanceId,
        int maximumCount,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumCount);
        return await dbContext.ProviderReconciliationSnapshots
            .AsNoTracking()
            .Where(entity => entity.ManagedEventInstanceId == managedEventInstanceId)
            .OrderByDescending(entity => entity.ObservedAt)
            .ThenByDescending(entity => entity.Id)
            .Take(maximumCount)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> TryAddAsync(
        ProviderReconciliationSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.ProviderReconciliationSnapshots.AddAsync(snapshot, cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (IsProviderReconciliationSnapshotConflict(exception))
        {
            dbContext.Entry(snapshot).State = EntityState.Detached;
            return false;
        }
    }

    public async Task PruneAsync(
        Guid managedEventInstanceId,
        int maximumExistingCount,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumExistingCount);
        var staleIds = await dbContext.ProviderReconciliationSnapshots
            .Where(entity => entity.ManagedEventInstanceId == managedEventInstanceId)
            .OrderByDescending(entity => entity.ObservedAt)
            .ThenByDescending(entity => entity.Id)
            .Skip(maximumExistingCount)
            .Select(entity => entity.Id)
            .ToArrayAsync(cancellationToken);
        if (staleIds.Length > 0)
        {
            await dbContext.ProviderReconciliationSnapshots
                .Where(entity => staleIds.Contains(entity.Id))
                .ExecuteDeleteAsync(cancellationToken);
        }
    }

    Task<Incident?> IIncidentRepository.GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Incidents
            .Include(entity => entity.Timeline)
            .SingleOrDefaultAsync(entity => entity.Id == id, cancellationToken);

    public Task<Incident?> GetUnresolvedAsync(
        Guid partnerAccountId,
        Guid managedEventInstanceId,
        string code,
        CancellationToken cancellationToken) =>
        dbContext.Incidents
            .Include(entity => entity.Timeline)
            .SingleOrDefaultAsync(
                entity => entity.PartnerAccountId == partnerAccountId
                    && entity.ManagedEventInstanceId == managedEventInstanceId
                    && entity.Code == code
                    && entity.Status != IncidentStatus.Resolved,
                cancellationToken);

    public Task<bool> HasAnyUnresolvedAsync(
        Guid partnerAccountId,
        Guid managedEventInstanceId,
        IReadOnlyCollection<string> codes,
        CancellationToken cancellationToken) =>
        dbContext.Incidents.AnyAsync(
            entity => entity.PartnerAccountId == partnerAccountId
                && entity.ManagedEventInstanceId == managedEventInstanceId
                && codes.Contains(entity.Code)
                && entity.Status != IncidentStatus.Resolved,
            cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, int>> CountUnresolvedByManagedInstancesAsync(
        Guid partnerAccountId,
        IReadOnlyCollection<Guid> managedEventInstanceIds,
        CancellationToken cancellationToken)
    {
        if (managedEventInstanceIds.Count == 0)
        {
            return new Dictionary<Guid, int>();
        }

        return await dbContext.Incidents
            .AsNoTracking()
            .Where(entity => entity.PartnerAccountId == partnerAccountId
                && managedEventInstanceIds.Contains(entity.ManagedEventInstanceId)
                && entity.Status != IncidentStatus.Resolved)
            .GroupBy(entity => entity.ManagedEventInstanceId)
            .ToDictionaryAsync(group => group.Key, group => group.Count(), cancellationToken);
    }

    public Task<PaginatedResult<Incident>> ListAsync(
        IQuerySpecification<Incident> specification,
        CancellationToken cancellationToken) =>
        dbContext.Incidents.AsNoTracking().ToPageAsync(specification, cancellationToken);

    public async Task AddAsync(Incident incident, CancellationToken cancellationToken) =>
        await dbContext.Incidents.AddAsync(incident, cancellationToken);

    public async Task<bool> TryAddAsync(Incident incident, CancellationToken cancellationToken)
    {
        await dbContext.Incidents.AddAsync(incident, cancellationToken);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (IsIncidentScopeConflict(exception))
        {
            foreach (var entry in incident.Timeline)
            {
                dbContext.Entry(entry).State = EntityState.Detached;
            }

            dbContext.Entry(incident).State = EntityState.Detached;

            return false;
        }
    }

    private async Task<bool> SaveRaceAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await dbContext.SaveChangesAsync(cancellationToken) > 0;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    private static bool IsIncidentScopeConflict(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "ix_incidents_unresolved_scope"
        };

    private static bool IsProviderReconciliationSnapshotConflict(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "ux_provider_reconciliation_snapshot_material_bucket"
        };

    private static bool IsProfileRevisionConflict(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "ix_customer_provisioning_profile_revisions_partner_account_id_"
        };

    private static bool IsOnboardingExternalReferenceConflict(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "ix_client_onboarding_orders_partner_account_id_external_source_external_reference"
        };

    private static bool IsCustomerExternalReferenceConflict(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "ix_customer_accounts_partner_account_id_external_reference"
        };
}

internal static class QueryableSpecificationExtensions
{
    public static async Task<PaginatedResult<TEntity>> ToPageAsync<TEntity>(
        this IQueryable<TEntity> query,
        IQuerySpecification<TEntity> specification,
        CancellationToken cancellationToken)
        where TEntity : class
    {
        if (specification.Criteria is not null)
        {
            query = query.Where(specification.Criteria);
        }

        var totalCount = await query.LongCountAsync(cancellationToken);
        var ordered = ApplyOrder(query, specification.Order);
        var page = specification.Page ?? new PageRequest();
        var items = await ordered
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return new PaginatedResult<TEntity>(items, page.PageNumber, page.PageSize, totalCount);
    }

    private static IOrderedQueryable<TEntity> ApplyOrder<TEntity>(
        IQueryable<TEntity> query,
        IReadOnlyList<QueryOrder<TEntity>> order)
        where TEntity : class
    {
        if (order.Count == 0)
        {
            return query.OrderBy(entity => EF.Property<Guid>(entity, "Id"));
        }

        IOrderedQueryable<TEntity>? ordered = null;
        foreach (var item in order)
        {
            ordered = ordered is null
                ? item.Descending
                    ? query.OrderByDescending(item.KeySelector)
                    : query.OrderBy(item.KeySelector)
                : item.Descending
                    ? ordered.ThenByDescending(item.KeySelector)
                    : ordered.ThenBy(item.KeySelector);
        }

        return ordered!;
    }
}
