// ABOUTME: Defines the audit-entry persistence port for the Control Plane Application layer.
// ABOUTME: Keeps AuditEntry entity access and query composition behind a repository boundary.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Evidence;

namespace Event.ControlPlane.Application.Persistence;

public interface IAuditEntryRepository
{
    Task<PaginatedResult<AuditEntry>> ListAsync(
        IQuerySpecification<AuditEntry> specification,
        CancellationToken cancellationToken);
    Task AddAsync(AuditEntry auditEntry, CancellationToken cancellationToken);
}
