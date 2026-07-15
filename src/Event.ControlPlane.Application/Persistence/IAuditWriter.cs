// ABOUTME: Defines the Application persistence port for durable audit entries.
// ABOUTME: Keeps audit storage implementation details outside the Application layer.

using Event.ControlPlane.Domain.Evidence;

namespace Event.ControlPlane.Application.Persistence;

public interface IAuditWriter
{
    Task AppendAsync(AuditEntry auditEntry, CancellationToken cancellationToken);
}
