// ABOUTME: Defines the event-deployment persistence port for the Control Plane Application layer.
// ABOUTME: Keeps EventDeployment entity access and query composition behind a repository boundary.

using ControlPlane.Application.Common;
using ControlPlane.Application.Specifications;
using ControlPlane.Domain.Deployments;

namespace ControlPlane.Application.Persistence;

public interface IEventDeploymentRepository
{
    Task AcquireMutationLockAsync(Guid id, CancellationToken cancellationToken) =>
        Task.CompletedTask;
    Task<EventDeployment?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<EventDeployment?> ReloadAsync(Guid id, CancellationToken cancellationToken) =>
        GetByIdAsync(id, cancellationToken);
    Task<PaginatedResult<EventDeployment>> ListAsync(
        IQuerySpecification<EventDeployment> specification,
        CancellationToken cancellationToken);
    Task AddAsync(EventDeployment deployment, CancellationToken cancellationToken);
}
