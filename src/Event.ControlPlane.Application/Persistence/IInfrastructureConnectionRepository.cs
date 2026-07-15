// ABOUTME: Defines the infrastructure-connection persistence port for the Application layer.
// ABOUTME: Keeps InfrastructureConnection entities and queries behind a repository boundary.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Infrastructure;

namespace Event.ControlPlane.Application.Persistence;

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
