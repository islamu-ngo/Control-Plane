// ABOUTME: Supplies semantically empty repositories for focused capacity-policy unit fixtures.
// ABOUTME: Lets tests wire the production capacity service while preserving real scenario repositories.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Partners;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Operations;

namespace Event.ControlPlane.Application.UnitTests;

internal static class CapacityPolicyTestFixtures
{
    public static ControlPlaneCapacityPolicyService Create(
        IPartnerAccountRepository partners,
        ICustomerAccountRepository customers,
        IManagedEventInstanceRepository? managedInstances = null,
        IProvisioningOperationRepository? operations = null,
        IClientOnboardingOrderRepository? onboardingOrders = null,
        ICustomerProvisioningProfileRevisionRepository? profiles = null) =>
        new(
            partners,
            customers,
            managedInstances ?? EmptyManagedEventInstanceRepository.Instance,
            operations ?? EmptyProvisioningOperationRepository.Instance,
            onboardingOrders ?? EmptyClientOnboardingOrderRepository.Instance,
            profiles ?? EmptyCustomerProvisioningProfileRepository.Instance);
}

internal sealed class InMemoryCommercialAttributionRepository : ICommercialAttributionRepository
{
    public List<CommercialAttributionEntry> Items { get; } = [];

    public Task<PaginatedResult<CommercialAttributionEntry>> ListAsync(
        IQuerySpecification<CommercialAttributionEntry> specification,
        CancellationToken cancellationToken)
    {
        var page = specification.Page ?? new PageRequest();
        var matches = specification.Criteria is null
            ? Items.ToArray()
            : Items.Where(specification.Criteria.Compile()).ToArray();
        return Task.FromResult(new PaginatedResult<CommercialAttributionEntry>(
            matches.Skip(page.Offset).Take(page.PageSize).ToArray(),
            page.PageNumber,
            page.PageSize,
            matches.LongLength));
    }

    public Task AddAsync(
        CommercialAttributionEntry entry,
        CancellationToken cancellationToken)
    {
        Items.Add(entry);
        return Task.CompletedTask;
    }

    public Task<bool> TryAddAsync(
        CommercialAttributionEntry entry,
        CancellationToken cancellationToken)
    {
        if (Items.Any(existing => existing.PartnerAccountId == entry.PartnerAccountId
            && existing.FactKey == entry.FactKey))
        {
            return Task.FromResult(false);
        }

        Items.Add(entry);
        return Task.FromResult(true);
    }
}

internal sealed class EmptyManagedEventInstanceRepository : IManagedEventInstanceRepository
{
    public static EmptyManagedEventInstanceRepository Instance { get; } = new();

    public Task<int> CountByCustomerAsync(Guid customerAccountId, CancellationToken cancellationToken) =>
        Task.FromResult(0);

    public Task<int> CountActiveByCustomerAsync(
        Guid customerAccountId,
        CancellationToken cancellationToken) => Task.FromResult(0);

    public Task<ManagedEventInstance?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult<ManagedEventInstance?>(null);

    public Task<ManagedEventInstance?> GetByDeploymentIdAsync(
        Guid deploymentId,
        CancellationToken cancellationToken) => Task.FromResult<ManagedEventInstance?>(null);

    public Task<ManagedEventInstance?> GetByPublicEndpointAsync(
        Uri publicEndpoint,
        CancellationToken cancellationToken) => Task.FromResult<ManagedEventInstance?>(null);

    public Task<PaginatedResult<ManagedEventInstance>> ListAsync(
        IQuerySpecification<ManagedEventInstance> specification,
        CancellationToken cancellationToken)
    {
        var page = specification.Page ?? new PageRequest();
        return Task.FromResult(new PaginatedResult<ManagedEventInstance>(
            [], page.PageNumber, page.PageSize, 0));
    }

    public Task AddAsync(ManagedEventInstance instance, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}

internal sealed class EmptyProvisioningOperationRepository : IProvisioningOperationRepository
{
    public static EmptyProvisioningOperationRepository Instance { get; } = new();

    public Task<int> CountActiveAsync(CancellationToken cancellationToken) => Task.FromResult(0);

    public Task<int> CountActiveByDeploymentAsync(
        Guid deploymentId,
        CancellationToken cancellationToken) => Task.FromResult(0);

    public Task<int> GetMaximumActiveByDeploymentAsync(CancellationToken cancellationToken) =>
        Task.FromResult(0);

    public Task<PaginatedResult<ProvisioningOperation>> ListByCustomerAsync(
        Guid customerAccountId,
        PageRequest page,
        CancellationToken cancellationToken) =>
        Task.FromResult(new PaginatedResult<ProvisioningOperation>(
            [], page.PageNumber, page.PageSize, 0));

    public Task<ProvisioningOperation?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult<ProvisioningOperation?>(null);

    public Task<ProvisioningOperation?> GetByIdempotencyRecordIdAsync(
        Guid idempotencyRecordId,
        CancellationToken cancellationToken) => Task.FromResult<ProvisioningOperation?>(null);

    public Task<ProvisioningOperation?> GetByDeploymentRevisionAsync(
        Guid deploymentId,
        long approvedRevision,
        CancellationToken cancellationToken) => Task.FromResult<ProvisioningOperation?>(null);

    public Task<ProvisioningOperation?> GetActiveByManagedInstanceAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken) => Task.FromResult<ProvisioningOperation?>(null);

    public Task<ProvisioningOperation?> GetLatestManagedInstanceLifecycleAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken) => Task.FromResult<ProvisioningOperation?>(null);

    public Task<PaginatedResult<ProvisioningOperation>> ListAsync(
        IQuerySpecification<ProvisioningOperation> specification,
        CancellationToken cancellationToken)
    {
        var page = specification.Page ?? new PageRequest();
        return Task.FromResult(new PaginatedResult<ProvisioningOperation>(
            [], page.PageNumber, page.PageSize, 0));
    }

    public Task AddAsync(ProvisioningOperation operation, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}

internal sealed class EmptyClientOnboardingOrderRepository : IClientOnboardingOrderRepository
{
    public static EmptyClientOnboardingOrderRepository Instance { get; } = new();

    public Task<int> CountActiveByCustomerAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        CancellationToken cancellationToken) => Task.FromResult(0);

    public Task<int> CountActiveDedicatedReservationsByCustomerAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        CancellationToken cancellationToken) => Task.FromResult(0);

    public Task<bool> HasActiveDedicatedReservationAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid orderId,
        Guid rootOperationId,
        CancellationToken cancellationToken) => Task.FromResult(false);

    public Task<ClientOnboardingOrder?> GetAsync(
        Guid partnerAccountId,
        Guid orderId,
        CancellationToken cancellationToken) => Task.FromResult<ClientOnboardingOrder?>(null);

    public Task<ClientOnboardingOrder?> GetByExternalReferenceAsync(
        Guid partnerAccountId,
        string externalSource,
        string externalReference,
        CancellationToken cancellationToken) => Task.FromResult<ClientOnboardingOrder?>(null);

    public Task<ClientOnboardingOrder?> GetByOperationIdAsync(
        Guid operationId,
        CancellationToken cancellationToken) => Task.FromResult<ClientOnboardingOrder?>(null);

    public Task<IReadOnlyList<ClientOnboardingOrder>> ListByCustomerAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        int maximumCount,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumCount);
        return Task.FromResult<IReadOnlyList<ClientOnboardingOrder>>([]);
    }

    public Task<bool> TryAddAsync(ClientOnboardingOrder order, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}

internal sealed class EmptyCustomerProvisioningProfileRepository
    : ICustomerProvisioningProfileRevisionRepository
{
    public static EmptyCustomerProvisioningProfileRepository Instance { get; } = new();

    public Task<int> CountByCustomerAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        CancellationToken cancellationToken) => Task.FromResult(0);

    public Task<CustomerProvisioningProfileRevision?> GetAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        long revision,
        CancellationToken cancellationToken) =>
        Task.FromResult<CustomerProvisioningProfileRevision?>(null);

    public Task<CustomerProvisioningProfileRevision?> GetLatestAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        CancellationToken cancellationToken) =>
        Task.FromResult<CustomerProvisioningProfileRevision?>(null);

    public Task<IReadOnlyList<CustomerProvisioningProfileRevision>> ListAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CustomerProvisioningProfileRevision>>([]);

    public Task<bool> TryAddAsync(
        CustomerProvisioningProfileRevision revision,
        CancellationToken cancellationToken) => throw new NotSupportedException();
}
