// ABOUTME: Defines the deployment-revision persistence port for the Control Plane Application layer.
// ABOUTME: Keeps EventDeploymentRevision entity access behind a repository boundary.

using Event.ControlPlane.Domain.Deployments;

namespace Event.ControlPlane.Application.Persistence;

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
