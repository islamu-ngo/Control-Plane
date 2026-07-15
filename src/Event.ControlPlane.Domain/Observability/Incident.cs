// ABOUTME: Models bounded operational incident state and its append-only transition timeline.
// ABOUTME: Requires explicit actor evidence for acknowledgement, notes, severity changes, and resolution.

using System.Collections.ObjectModel;
using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Observability;

public enum IncidentSeverity
{
    Low,
    Medium,
    High,
    Critical
}

public enum IncidentStatus
{
    Open,
    Acknowledged,
    Resolved
}

public sealed class Incident
{
    public const int MaximumTimelineEntries = 100;

    private readonly List<IncidentTimelineEntry> _timeline = [];
    private readonly ReadOnlyCollection<IncidentTimelineEntry> _readOnlyTimeline;

    private Incident()
    {
        Code = null!;
        Title = null!;
        _readOnlyTimeline = _timeline.AsReadOnly();
    }

    private Incident(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid? deploymentId,
        Guid managedEventInstanceId,
        string code,
        IncidentSeverity severity,
        string title,
        Guid openingEntryId,
        string actorId,
        string openingMessage,
        DateTimeOffset openedAt)
        : this()
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        PartnerAccountId = DomainIdentity.RequireVersion7(partnerAccountId, nameof(partnerAccountId));
        CustomerAccountId = DomainIdentity.RequireVersion7(customerAccountId, nameof(customerAccountId));
        DeploymentId = deploymentId.HasValue
            ? DomainIdentity.RequireVersion7(deploymentId.Value, nameof(deploymentId))
            : null;
        ManagedEventInstanceId = DomainIdentity.RequireVersion7(
            managedEventInstanceId,
            nameof(managedEventInstanceId));
        Code = DomainGuard.Required(code, 100, nameof(code));
        Severity = severity;
        Title = DomainGuard.Required(title, 300, nameof(title));
        Status = IncidentStatus.Open;
        OpenedAt = UtcTime.Require(openedAt, nameof(openedAt));
        UpdatedAt = OpenedAt;
        Append(openingEntryId, IncidentTimelineKind.Opened, actorId, openingMessage, openedAt);
    }

    public Guid Id { get; }
    public Guid PartnerAccountId { get; }
    public Guid CustomerAccountId { get; }
    public Guid? DeploymentId { get; }
    public Guid ManagedEventInstanceId { get; }
    public string Code { get; }
    public IncidentSeverity Severity { get; private set; }
    public string Title { get; }
    public IncidentStatus Status { get; private set; }
    public DateTimeOffset OpenedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }
    public IReadOnlyList<IncidentTimelineEntry> Timeline => _readOnlyTimeline;

    public static Incident Open(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid? deploymentId,
        Guid managedEventInstanceId,
        string code,
        IncidentSeverity severity,
        string title,
        Guid openingEntryId,
        string actorId,
        string openingMessage,
        DateTimeOffset openedAt) =>
        new(
            id,
            partnerAccountId,
            customerAccountId,
            deploymentId,
            managedEventInstanceId,
            code,
            severity,
            title,
            openingEntryId,
            actorId,
            openingMessage,
            openedAt);

    public void Acknowledge(Guid entryId, string actorId, string message, DateTimeOffset acknowledgedAt)
    {
        EnsureOpen();
        Append(entryId, IncidentTimelineKind.Acknowledged, actorId, message, acknowledgedAt);
        Status = IncidentStatus.Acknowledged;
    }

    public void AddNote(Guid entryId, string actorId, string message, DateTimeOffset addedAt)
    {
        EnsureUnresolved();
        Append(entryId, IncidentTimelineKind.NoteAdded, actorId, message, addedAt);
    }

    public void ChangeSeverity(
        IncidentSeverity severity,
        Guid entryId,
        string actorId,
        string message,
        DateTimeOffset changedAt)
    {
        EnsureUnresolved();
        if (severity == Severity)
        {
            throw new InvalidOperationException("The incident already has that severity.");
        }

        Append(entryId, IncidentTimelineKind.SeverityChanged, actorId, message, changedAt);
        Severity = severity;
    }

    public void Resolve(Guid entryId, string actorId, string message, DateTimeOffset resolvedAt)
    {
        EnsureUnresolved();
        Append(entryId, IncidentTimelineKind.Resolved, actorId, message, resolvedAt);
        Status = IncidentStatus.Resolved;
        ResolvedAt = resolvedAt;
    }

    private void Append(
        Guid entryId,
        IncidentTimelineKind kind,
        string actorId,
        string message,
        DateTimeOffset occurredAt)
    {
        UtcTime.RequireNotBefore(occurredAt, UpdatedAt, nameof(occurredAt));
        if (_timeline.Count >= MaximumTimelineEntries)
        {
            throw new InvalidOperationException("The incident timeline has reached its bounded capacity.");
        }

        _timeline.Add(new IncidentTimelineEntry(entryId, kind, actorId, message, occurredAt));
        UpdatedAt = occurredAt;
    }

    private void EnsureOpen()
    {
        if (Status != IncidentStatus.Open)
        {
            throw new InvalidOperationException("Only an open incident can be acknowledged.");
        }
    }

    private void EnsureUnresolved()
    {
        if (Status == IncidentStatus.Resolved)
        {
            throw new InvalidOperationException("A resolved incident cannot be changed.");
        }
    }
}
