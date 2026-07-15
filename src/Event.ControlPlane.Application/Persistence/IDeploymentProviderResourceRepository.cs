// ABOUTME: Defines the deployment provider-resource persistence port.
// ABOUTME: Keeps DeploymentProviderResource entities behind a capability-specific repository boundary.

using Event.ControlPlane.Domain.Operations;

namespace Event.ControlPlane.Application.Persistence;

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
