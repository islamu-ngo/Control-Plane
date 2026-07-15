// ABOUTME: Defines the incident persistence port for the Control Plane Application layer.
// ABOUTME: Keeps Incident entities, unresolved counts, and query composition behind a repository boundary.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Observability;

namespace Event.ControlPlane.Application.Persistence;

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
