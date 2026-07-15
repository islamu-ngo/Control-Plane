// ABOUTME: Defines the managed-instance persistence port for the Control Plane Application layer.
// ABOUTME: Keeps ManagedEventInstance entities and queries behind a repository boundary.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Deployments;

namespace Event.ControlPlane.Application.Persistence;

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
