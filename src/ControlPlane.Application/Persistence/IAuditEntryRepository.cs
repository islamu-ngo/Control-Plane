// ABOUTME: Defines the audit-entry persistence port for the Control Plane Application layer.
// ABOUTME: Keeps AuditEntry entity access and query composition behind a repository boundary.

using ControlPlane.Application.Common;
using ControlPlane.Application.Specifications;
using ControlPlane.Domain.Evidence;

namespace ControlPlane.Application.Persistence;

public interface IAuditEntryRepository
{
    Task<PaginatedResult<AuditEntry>> ListAsync(
        IQuerySpecification<AuditEntry> specification,
        CancellationToken cancellationToken);
    Task AddAsync(AuditEntry auditEntry, CancellationToken cancellationToken);
}
