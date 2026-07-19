// ABOUTME: Defines the support-grant persistence port for the Control Plane Application layer.
// ABOUTME: Keeps SupportGrant entity access and query composition behind a repository boundary.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Support;

namespace Event.ControlPlane.Application.Persistence;

public interface ISupportGrantRepository
{
    Task<SupportGrant?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<SupportGrant?> ReloadAsync(Guid id, CancellationToken cancellationToken) =>
        GetByIdAsync(id, cancellationToken);
    Task<SupportGrant?> GetByIdNoTrackingAsync(Guid id, CancellationToken cancellationToken) =>
        GetByIdAsync(id, cancellationToken);
    Task<PaginatedResult<SupportGrant>> ListAsync(
        IQuerySpecification<SupportGrant> specification,
        CancellationToken cancellationToken);
    Task AddAsync(SupportGrant supportGrant, CancellationToken cancellationToken);
}
