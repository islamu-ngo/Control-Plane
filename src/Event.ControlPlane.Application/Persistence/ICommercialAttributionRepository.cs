// ABOUTME: Defines the commercial-attribution persistence port for the Application layer.
// ABOUTME: Keeps CommercialAttributionEntry entities and queries behind a repository boundary.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Evidence;

namespace Event.ControlPlane.Application.Persistence;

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
