// ABOUTME: Records one immutable actor-attributed transition or note on an operational incident.
// ABOUTME: Preserves the closed timeline kind and bounded message evidence owned by the incident aggregate.

using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Observability;

public enum IncidentTimelineKind
{
    Opened,
    Acknowledged,
    NoteAdded,
    SeverityChanged,
    Resolved
}

public sealed class IncidentTimelineEntry
{
    internal IncidentTimelineEntry(
        Guid id,
        IncidentTimelineKind kind,
        string actorId,
        string message,
        DateTimeOffset occurredAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        Kind = kind;
        ActorId = DomainGuard.Required(actorId, 200, nameof(actorId));
        Message = DomainGuard.Required(message, 1000, nameof(message));
        OccurredAt = UtcTime.Require(occurredAt, nameof(occurredAt));
    }

    public Guid Id { get; }
    public IncidentTimelineKind Kind { get; }
    public string ActorId { get; }
    public string Message { get; }
    public DateTimeOffset OccurredAt { get; }
}
