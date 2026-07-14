// ABOUTME: Defines capability-specific persistence ports that return Control Plane Domain entities.
// ABOUTME: Avoids generic CRUD and keeps query composition behind immutable Application specifications.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Messaging;
using Event.ControlPlane.Domain.Observability;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Operations;
using Event.ControlPlane.Domain.Registration;
using Event.ControlPlane.Domain.Support;

namespace Event.ControlPlane.Application.Persistence;

public interface IPartnerAccountRepository
{
    Task AcquireCapacityLockAsync(Guid partnerAccountId, CancellationToken cancellationToken);
    Task<PartnerAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<PartnerAccount?> ReloadAsync(Guid id, CancellationToken cancellationToken) =>
        GetByIdAsync(id, cancellationToken);
    Task<PartnerAccount?> GetActiveAsync(CancellationToken cancellationToken);
    Task AddAsync(PartnerAccount partnerAccount, CancellationToken cancellationToken);
}

public interface ICustomerAccountRepository
{
    Task<int> CountActiveAsync(Guid partnerAccountId, CancellationToken cancellationToken);
    Task<CustomerAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<CustomerAccount?> ReloadAsync(Guid id, CancellationToken cancellationToken) =>
        GetByIdAsync(id, cancellationToken);
    Task<CustomerAccount?> GetByExternalReferenceAsync(
        Guid partnerAccountId,
        string externalReference,
        CancellationToken cancellationToken) =>
        Task.FromResult<CustomerAccount?>(null);
    Task<PaginatedResult<CustomerAccount>> ListAsync(
        IQuerySpecification<CustomerAccount> specification,
        CancellationToken cancellationToken);
    Task AddAsync(CustomerAccount customerAccount, CancellationToken cancellationToken);
    async Task<bool> TryAddAsync(
        CustomerAccount customerAccount,
        CancellationToken cancellationToken)
    {
        await AddAsync(customerAccount, cancellationToken);
        return true;
    }
}

public interface IInfrastructureConnectionRepository
{
    Task<InfrastructureConnection?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<InfrastructureConnection?> ReloadAsync(Guid id, CancellationToken cancellationToken) =>
        GetByIdAsync(id, cancellationToken);
    Task<PaginatedResult<InfrastructureConnection>> ListAsync(
        IQuerySpecification<InfrastructureConnection> specification,
        CancellationToken cancellationToken);
    Task AddAsync(InfrastructureConnection connection, CancellationToken cancellationToken);
}

public interface IEventDeploymentRepository
{
    Task<EventDeployment?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<EventDeployment?> ReloadAsync(Guid id, CancellationToken cancellationToken) =>
        GetByIdAsync(id, cancellationToken);
    Task<PaginatedResult<EventDeployment>> ListAsync(
        IQuerySpecification<EventDeployment> specification,
        CancellationToken cancellationToken);
    Task AddAsync(EventDeployment deployment, CancellationToken cancellationToken);
}

public interface IEventDeploymentRevisionRepository
{
    Task<EventDeploymentRevision?> GetAsync(
        Guid deploymentId,
        long revision,
        CancellationToken cancellationToken);
    Task<EventDeploymentRevision?> ReloadAsync(
        Guid deploymentId,
        long revision,
        CancellationToken cancellationToken) =>
        GetAsync(deploymentId, revision, cancellationToken);
    Task<EventDeploymentRevision?> GetLatestAsync(
        Guid deploymentId,
        CancellationToken cancellationToken);
    Task AddAsync(EventDeploymentRevision revision, CancellationToken cancellationToken);
}

public interface IManagedEventInstanceRepository
{
    Task<int> CountByCustomerAsync(Guid customerAccountId, CancellationToken cancellationToken);
    Task<int> CountActiveByCustomerAsync(Guid customerAccountId, CancellationToken cancellationToken) =>
        CountByCustomerAsync(customerAccountId, cancellationToken);
    Task<ManagedEventInstance?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<ManagedEventInstance?> ReloadAsync(Guid id, CancellationToken cancellationToken) =>
        GetByIdAsync(id, cancellationToken);
    Task<ManagedEventInstance?> GetByDeploymentIdAsync(Guid deploymentId, CancellationToken cancellationToken);
    Task<ManagedEventInstance?> GetByPublicEndpointAsync(Uri publicEndpoint, CancellationToken cancellationToken);
    Task<PaginatedResult<ManagedEventInstance>> ListAsync(
        IQuerySpecification<ManagedEventInstance> specification,
        CancellationToken cancellationToken);
    Task AddAsync(ManagedEventInstance instance, CancellationToken cancellationToken);
}

public interface ICustomerProvisioningProfileRevisionRepository
{
    Task<int> CountByCustomerAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        CancellationToken cancellationToken);
    async Task<CustomerProvisioningProfileRevision?> GetByIdAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid id,
        CancellationToken cancellationToken) =>
        (await ListAsync(partnerAccountId, customerAccountId, cancellationToken))
        .SingleOrDefault(revision => revision.Id == id);
    Task<CustomerProvisioningProfileRevision?> GetAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        long revision,
        CancellationToken cancellationToken);
    Task<CustomerProvisioningProfileRevision?> ReloadAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        long revision,
        CancellationToken cancellationToken) =>
        GetAsync(partnerAccountId, customerAccountId, revision, cancellationToken);
    Task<CustomerProvisioningProfileRevision?> GetLatestAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<CustomerProvisioningProfileRevision>> ListAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        CancellationToken cancellationToken);
    Task<bool> TryAddAsync(
        CustomerProvisioningProfileRevision revision,
        CancellationToken cancellationToken);
}

public interface IClientOnboardingOrderRepository
{
    Task<int> CountActiveByCustomerAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        CancellationToken cancellationToken);
    Task<int> CountActiveDedicatedReservationsByCustomerAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        CancellationToken cancellationToken) =>
        Task.FromResult(0);
    Task<bool> HasActiveDedicatedReservationAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid orderId,
        Guid rootOperationId,
        CancellationToken cancellationToken) =>
        Task.FromResult(false);
    Task<ClientOnboardingOrder?> GetAsync(
        Guid partnerAccountId,
        Guid orderId,
        CancellationToken cancellationToken);
    Task<ClientOnboardingOrder?> ReloadAsync(
        Guid partnerAccountId,
        Guid orderId,
        CancellationToken cancellationToken) =>
        GetAsync(partnerAccountId, orderId, cancellationToken);
    Task<ClientOnboardingOrder?> GetByExternalReferenceAsync(
        Guid partnerAccountId,
        string externalSource,
        string externalReference,
        CancellationToken cancellationToken);
    Task<ClientOnboardingOrder?> GetByOperationIdAsync(
        Guid operationId,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<ClientOnboardingOrder>> ListByCustomerAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        int maximumCount,
        CancellationToken cancellationToken);
    Task<bool> TryAddAsync(ClientOnboardingOrder order, CancellationToken cancellationToken);
}

public interface IClientOnboardingTenantPreviewRepository
{
    Task<ClientOnboardingTenantPreview?> GetAsync(
        Guid partnerAccountId,
        Guid previewId,
        CancellationToken cancellationToken);
    Task AddAsync(ClientOnboardingTenantPreview preview, CancellationToken cancellationToken);
}

public interface IClientOnboardingDedicatedPreviewRepository
{
    Task<ClientOnboardingDedicatedPreview?> GetAsync(
        Guid partnerAccountId,
        Guid previewId,
        CancellationToken cancellationToken);
    Task AddAsync(ClientOnboardingDedicatedPreview preview, CancellationToken cancellationToken);
}

public interface IManagedTenantBindingRepository
{
    Task<ManagedTenantBinding?> GetAsync(
        Guid partnerAccountId,
        Guid bindingId,
        CancellationToken cancellationToken);
    Task<ManagedTenantBinding?> GetByProvisioningOperationAsync(
        Guid provisioningOperationId,
        CancellationToken cancellationToken);
    Task AddAsync(ManagedTenantBinding binding, CancellationToken cancellationToken);
}

public interface ICallbackSubscriptionRepository
{
    Task<CallbackSubscription?> GetAsync(
        Guid partnerAccountId,
        Guid subscriptionId,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<CallbackSubscription>> ListAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        int maximumCount,
        CancellationToken cancellationToken);
    Task AddAsync(CallbackSubscription subscription, CancellationToken cancellationToken);
}

public interface IClientOnboardingCallbackDeliveryRepository
{
    Task<ClientOnboardingCallbackDelivery?> GetAsync(
        Guid partnerAccountId,
        Guid deliveryId,
        CancellationToken cancellationToken);
    Task<ClientOnboardingCallbackDelivery?> GetByEventIdAsync(
        Guid eventId,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<ClientOnboardingCallbackDelivery>> ListByOrderAsync(
        Guid partnerAccountId,
        Guid onboardingOrderId,
        ClientOnboardingCallbackDeliveryStatus? status,
        int maximumCount,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<ClientOnboardingCallbackDelivery>> ListDueAsync(
        DateTimeOffset dueAt,
        int maximumCount,
        CancellationToken cancellationToken);
    Task<ClientOnboardingCallbackDelivery?> TryClaimAsync(
        Guid id,
        string claimOwner,
        DateTimeOffset claimedAt,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken);
    Task AddAsync(
        ClientOnboardingCallbackDelivery delivery,
        CancellationToken cancellationToken);
}

public interface IManagedInstanceProviderResourceBindingRepository
{
    Task<IReadOnlyList<ManagedInstanceProviderResourceBinding>> ListByInstanceAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken);
    Task AddAsync(
        ManagedInstanceProviderResourceBinding binding,
        CancellationToken cancellationToken);
}

public interface IProvisioningOperationRepository
{
    Task<int> CountActiveAsync(CancellationToken cancellationToken);
    Task<int> CountActiveByDeploymentAsync(Guid deploymentId, CancellationToken cancellationToken);
    Task<int> GetMaximumActiveByDeploymentAsync(CancellationToken cancellationToken);
    Task<PaginatedResult<ProvisioningOperation>> ListByCustomerAsync(
        Guid customerAccountId,
        PageRequest page,
        CancellationToken cancellationToken);
    Task<ProvisioningOperation?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<ProvisioningOperation?> ReloadAsync(Guid id, CancellationToken cancellationToken) =>
        GetByIdAsync(id, cancellationToken);
    Task<ProvisioningOperation?> GetByIdempotencyRecordIdAsync(
        Guid idempotencyRecordId,
        CancellationToken cancellationToken);
    Task<ProvisioningOperation?> GetByDeploymentRevisionAsync(
        Guid deploymentId,
        long approvedRevision,
        CancellationToken cancellationToken);
    Task<ProvisioningOperation?> GetActiveByManagedInstanceAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken);
    Task<ProvisioningOperation?> GetLatestManagedInstanceLifecycleAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken);
    Task<ProvisioningOperation?> GetActiveByClientOnboardingOrderAsync(
        Guid clientOnboardingOrderId,
        CancellationToken cancellationToken) =>
        Task.FromResult<ProvisioningOperation?>(null);
    Task<PaginatedResult<ProvisioningOperation>> ListAsync(
        IQuerySpecification<ProvisioningOperation> specification,
        CancellationToken cancellationToken);
    Task AddAsync(ProvisioningOperation operation, CancellationToken cancellationToken);
}

public interface IDeploymentProviderResourceRepository
{
    Task<DeploymentProviderResource?> GetAsync(
        Guid deploymentId,
        DeploymentProviderResourceKind kind,
        string logicalKey,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<DeploymentProviderResource>> ListByDeploymentAsync(
        Guid deploymentId,
        CancellationToken cancellationToken);
    Task AddAsync(DeploymentProviderResource resource, CancellationToken cancellationToken);
}

public interface IRegistrationChallengeRepository
{
    Task<RegistrationChallenge?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult<RegistrationChallenge?>(null);
    Task<RegistrationChallenge?> GetActiveByInstanceIdAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<RegistrationChallenge>> ListCleanupDueAsync(
        DateTimeOffset dueAt,
        int maximumCount,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RegistrationChallenge>>([]);
    Task AddAsync(RegistrationChallenge challenge, CancellationToken cancellationToken);
}

public interface IMachineCredentialMetadataRepository
{
    Task<MachineCredentialMetadata?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<MachineCredentialMetadata?> GetActiveByDirectionAsync(
        Guid managedEventInstanceId,
        MachineCredentialDirection direction,
        DateTimeOffset activeAt,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<MachineCredentialMetadata>> ListByInstanceIdAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken);
    Task AddAsync(MachineCredentialMetadata credential, CancellationToken cancellationToken);
}

public interface ISupportGrantRepository
{
    Task<SupportGrant?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<PaginatedResult<SupportGrant>> ListAsync(
        IQuerySpecification<SupportGrant> specification,
        CancellationToken cancellationToken);
    Task AddAsync(SupportGrant supportGrant, CancellationToken cancellationToken);
}

public interface IAuditEntryRepository
{
    Task<PaginatedResult<AuditEntry>> ListAsync(
        IQuerySpecification<AuditEntry> specification,
        CancellationToken cancellationToken);
    Task AddAsync(AuditEntry auditEntry, CancellationToken cancellationToken);
}

public interface ICommercialAttributionRepository
{
    Task<PaginatedResult<CommercialAttributionEntry>> ListAsync(
        IQuerySpecification<CommercialAttributionEntry> specification,
        CancellationToken cancellationToken);
    Task AddAsync(CommercialAttributionEntry entry, CancellationToken cancellationToken);
    async Task<bool> TryAddAsync(
        CommercialAttributionEntry entry,
        CancellationToken cancellationToken)
    {
        await AddAsync(entry, cancellationToken);
        return true;
    }
}

public interface IOutboxRepository
{
    Task<OutboxMessage?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<OutboxMessage>> ListDueAsync(
        DateTimeOffset dueAt,
        int maximumCount,
        CancellationToken cancellationToken);

    Task<OutboxMessage?> TryMarkAsProcessingAsync(
        Guid id,
        string claimOwner,
        DateTimeOffset processingAt,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken);

    Task<bool> MarkCompletedAsync(
        Guid id,
        string claimOwner,
        DateTimeOffset completedAt,
        CancellationToken cancellationToken);

    Task<bool> MarkFailedAsync(
        Guid id,
        string claimOwner,
        string redactedError,
        DateTimeOffset failedAt,
        int initialRetryDelaySeconds,
        int maxRetryDelaySeconds,
        CancellationToken cancellationToken);

    Task<bool> MarkDeadLetteredAsync(
        Guid id,
        string claimOwner,
        string redactedError,
        DateTimeOffset deadLetteredAt,
        CancellationToken cancellationToken);

    Task AddAsync(OutboxMessage message, CancellationToken cancellationToken);
}

public interface IIdempotencyRepository
{
    Task<IdempotencyRecord?> GetAsync(
        string route,
        string actorId,
        string key,
        CancellationToken cancellationToken);
    Task<bool> TryAddAsync(IdempotencyRecord record, CancellationToken cancellationToken);
    Task<bool> CompleteAsync(
        Guid id,
        int statusCode,
        string? result,
        DateTimeOffset completedAt,
        CancellationToken cancellationToken);
    Task<bool> FailAsync(
        Guid id,
        int statusCode,
        string? result,
        DateTimeOffset completedAt,
        CancellationToken cancellationToken);
}

public interface IInstanceSnapshotRepository
{
    Task<InstanceSnapshot?> GetLatestAsync(Guid managedEventInstanceId, CancellationToken cancellationToken);
    Task AddAsync(InstanceSnapshot snapshot, CancellationToken cancellationToken);
}

public interface IBackupSnapshotRepository
{
    Task<BackupSnapshot?> GetLatestAsync(Guid managedEventInstanceId, CancellationToken cancellationToken);
    Task<PaginatedResult<BackupSnapshot>> ListAsync(
        IQuerySpecification<BackupSnapshot> specification,
        CancellationToken cancellationToken);
    Task AddAsync(BackupSnapshot snapshot, CancellationToken cancellationToken);
}

public interface IProviderReconciliationSnapshotRepository
{
    Task AcquireMutationLockAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken);
    Task<ProviderReconciliationSnapshot?> GetLatestAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken);
    Task<ProviderReconciliationSnapshot?> GetInObservationBucketAsync(
        Guid managedEventInstanceId,
        string materialHash,
        long observationBucket,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<ProviderReconciliationSnapshot>> ListLatestAsync(
        Guid managedEventInstanceId,
        int maximumCount,
        CancellationToken cancellationToken);
    Task<bool> TryAddAsync(
        ProviderReconciliationSnapshot snapshot,
        CancellationToken cancellationToken);
    Task PruneAsync(
        Guid managedEventInstanceId,
        int maximumExistingCount,
        CancellationToken cancellationToken);
}

public interface IIncidentRepository
{
    Task<Incident?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<Incident?> GetUnresolvedAsync(
        Guid partnerAccountId,
        Guid managedEventInstanceId,
        string code,
        CancellationToken cancellationToken) =>
        Task.FromResult<Incident?>(null);
    Task<bool> HasAnyUnresolvedAsync(
        Guid partnerAccountId,
        Guid managedEventInstanceId,
        IReadOnlyCollection<string> codes,
        CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<Guid, int>> CountUnresolvedByManagedInstancesAsync(
        Guid partnerAccountId,
        IReadOnlyCollection<Guid> managedEventInstanceIds,
        CancellationToken cancellationToken);
    Task<PaginatedResult<Incident>> ListAsync(
        IQuerySpecification<Incident> specification,
        CancellationToken cancellationToken);
    Task AddAsync(Incident incident, CancellationToken cancellationToken);
    async Task<bool> TryAddAsync(Incident incident, CancellationToken cancellationToken)
    {
        await AddAsync(incident, cancellationToken);
        return true;
    }
}
