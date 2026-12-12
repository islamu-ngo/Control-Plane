// ABOUTME: Defines the commercial-attribution persistence port for the Application layer.
// ABOUTME: Keeps CommercialAttributionEntry entities and queries behind a repository boundary.

using ControlPlane.Application.Common;
using ControlPlane.Application.Specifications;
using ControlPlane.Domain.Evidence;

namespace ControlPlane.Application.Persistence;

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
