// ABOUTME: Defines the Application persistence port for durable audit entries.
// ABOUTME: Keeps audit storage implementation details outside the Application layer.

using ControlPlane.Domain.Evidence;

namespace ControlPlane.Application.Persistence;

public interface IAuditWriter
{
    Task AppendAsync(AuditEntry auditEntry, CancellationToken cancellationToken);
}
