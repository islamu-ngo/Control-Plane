// ABOUTME: Defines the provisioning-operation persistence port for the Application layer.
// ABOUTME: Keeps ProvisioningOperation entities and queries behind a repository boundary.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Operations;

namespace Event.ControlPlane.Application.Persistence;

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
    Task<ProvisioningOperation?> GetLatestDirectByDeploymentAsync(
        Guid deploymentId,
        CancellationToken cancellationToken) =>
        Task.FromResult<ProvisioningOperation?>(null);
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
