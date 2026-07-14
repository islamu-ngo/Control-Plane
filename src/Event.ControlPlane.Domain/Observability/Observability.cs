// ABOUTME: Models bounded instance, backup, and incident observations without Event business payloads.
// ABOUTME: Keeps snapshots immutable and requires every incident transition to append explicit timeline evidence.

using System.Collections.ObjectModel;
using Event.ControlPlane.Domain.Common;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Infrastructure;

namespace Event.ControlPlane.Domain.Observability;

public enum InstanceHealthState
{
    Unknown,
    Healthy,
    Degraded,
    Unavailable
}

public sealed class InstanceSnapshot
{
    private InstanceSnapshot(
        Guid id,
        Guid managedEventInstanceId,
        InstanceHealthState healthState,
        InstanceCompatibilityState compatibilityState,
        string eventVersion,
        IReadOnlyDictionary<string, string>? metadata,
        DateTimeOffset observedAt,
        DateTimeOffset receivedAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        ManagedEventInstanceId = DomainIdentity.RequireVersion7(
            managedEventInstanceId,
            nameof(managedEventInstanceId));
        HealthState = healthState;
        CompatibilityState = compatibilityState;
        EventVersion = DomainGuard.Required(eventVersion, 100, nameof(eventVersion));
        Metadata = DomainGuard.Metadata(metadata, nameof(metadata));
        ObservedAt = UtcTime.Require(observedAt, nameof(observedAt));
        ReceivedAt = UtcTime.Require(receivedAt, nameof(receivedAt));
        if (ReceivedAt < ObservedAt)
        {
            throw new ArgumentOutOfRangeException(nameof(receivedAt));
        }
    }

    public Guid Id { get; }
    public Guid ManagedEventInstanceId { get; }
    public InstanceHealthState HealthState { get; }
    public InstanceCompatibilityState CompatibilityState { get; }
    public string EventVersion { get; }
    public IReadOnlyDictionary<string, string> Metadata { get; }
    public DateTimeOffset ObservedAt { get; }
    public DateTimeOffset ReceivedAt { get; }

    public static InstanceSnapshot Create(
        Guid id,
        Guid managedEventInstanceId,
        InstanceHealthState healthState,
        InstanceCompatibilityState compatibilityState,
        string eventVersion,
        IReadOnlyDictionary<string, string>? metadata,
        DateTimeOffset observedAt,
        DateTimeOffset receivedAt) =>
        new(
            id,
            managedEventInstanceId,
            healthState,
            compatibilityState,
            eventVersion,
            metadata,
            observedAt,
            receivedAt);

    public bool IsFreshAt(DateTimeOffset at, TimeSpan maximumAge)
    {
        UtcTime.RequireNotBefore(at, ObservedAt, nameof(at));
        if (maximumAge <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumAge));
        }

        return at - ObservedAt <= maximumAge;
    }
}

public enum BackupSnapshotStatus
{
    Pending,
    Running,
    Succeeded,
    Failed
}

public enum ProviderReconciliationDriftCode
{
    ProjectIdentity,
    EnvironmentIdentity,
    ServerIdentity,
    ServiceIdentity,
    ServiceName,
    ServicePlacement,
    ServiceCompose,
    ServiceEnvironment,
    ServiceEnvironmentIndeterminate,
    ServiceDomains,
    ServiceDomainsIndeterminate
}

public static class ProviderReconciliationEvidenceCodes
{
    public static bool IsIndeterminate(ProviderReconciliationDriftCode code) =>
        code is ProviderReconciliationDriftCode.ServiceEnvironmentIndeterminate
            or ProviderReconciliationDriftCode.ServiceDomainsIndeterminate;
}

public sealed class BackupSnapshot
{
    private BackupSnapshot(
        Guid id,
        Guid managedEventInstanceId,
        string providerReference,
        BackupSnapshotStatus status,
        long? sizeBytes,
        string? redactedErrorCode,
        DateTimeOffset startedAt,
        DateTimeOffset observedAt,
        DateTimeOffset? completedAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        ManagedEventInstanceId = DomainIdentity.RequireVersion7(
            managedEventInstanceId,
            nameof(managedEventInstanceId));
        ProviderReference = DomainGuard.Required(providerReference, 200, nameof(providerReference));
        if (sizeBytes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeBytes));
        }

        StartedAt = UtcTime.Require(startedAt, nameof(startedAt));
        ObservedAt = UtcTime.Require(observedAt, nameof(observedAt));
        if (ObservedAt < StartedAt)
        {
            throw new ArgumentOutOfRangeException(nameof(observedAt));
        }

        var terminal = status is BackupSnapshotStatus.Succeeded or BackupSnapshotStatus.Failed;
        if (terminal != completedAt.HasValue)
        {
            throw new ArgumentException("Only terminal backup snapshots have a completion time.", nameof(completedAt));
        }

        if (completedAt.HasValue)
        {
            UtcTime.RequireNotBefore(completedAt.Value, StartedAt, nameof(completedAt));
            if (completedAt > ObservedAt)
            {
                throw new ArgumentOutOfRangeException(nameof(completedAt));
            }
        }

        if ((status == BackupSnapshotStatus.Failed) != !string.IsNullOrWhiteSpace(redactedErrorCode))
        {
            throw new ArgumentException("Only failed backups require a redacted error code.", nameof(redactedErrorCode));
        }

        Status = status;
        SizeBytes = sizeBytes;
        RedactedErrorCode = DomainGuard.Optional(redactedErrorCode, 100, nameof(redactedErrorCode));
        CompletedAt = completedAt;
    }

    public Guid Id { get; }
    public Guid ManagedEventInstanceId { get; }
    public string ProviderReference { get; }
    public BackupSnapshotStatus Status { get; }
    public long? SizeBytes { get; }
    public string? RedactedErrorCode { get; }
    public DateTimeOffset StartedAt { get; }
    public DateTimeOffset ObservedAt { get; }
    public DateTimeOffset? CompletedAt { get; }

    public static BackupSnapshot Create(
        Guid id,
        Guid managedEventInstanceId,
        string providerReference,
        BackupSnapshotStatus status,
        long? sizeBytes,
        string? redactedErrorCode,
        DateTimeOffset startedAt,
        DateTimeOffset observedAt,
        DateTimeOffset? completedAt) =>
        new(
            id,
            managedEventInstanceId,
            providerReference,
            status,
            sizeBytes,
            redactedErrorCode,
            startedAt,
            observedAt,
            completedAt);
}

public sealed class ProviderReconciliationSnapshot
{
    public static readonly TimeSpan FreshnessWindow = TimeSpan.FromMinutes(2);

    private ProviderReconciliationSnapshot()
    {
        DesiredSpecificationHash = null!;
        DesiredPreviewHash = null!;
        DesiredStateHash = null!;
        ObservedStateHash = null!;
        MaterialHash = null!;
        DriftCodes = Array.AsReadOnly(Array.Empty<ProviderReconciliationDriftCode>());
    }

    private ProviderReconciliationSnapshot(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid managedEventInstanceId,
        Guid deploymentId,
        Guid infrastructureConnectionId,
        long desiredRevision,
        string desiredSpecificationHash,
        string desiredPreviewHash,
        string desiredStateHash,
        string observedStateHash,
        string materialHash,
        IEnumerable<ProviderReconciliationDriftCode> driftCodes,
        ProviderResourceOwnership serviceOwnership,
        DateTimeOffset observedAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        PartnerAccountId = DomainIdentity.RequireVersion7(partnerAccountId, nameof(partnerAccountId));
        CustomerAccountId = DomainIdentity.RequireVersion7(customerAccountId, nameof(customerAccountId));
        ManagedEventInstanceId = DomainIdentity.RequireVersion7(
            managedEventInstanceId,
            nameof(managedEventInstanceId));
        DeploymentId = DomainIdentity.RequireVersion7(deploymentId, nameof(deploymentId));
        InfrastructureConnectionId = DomainIdentity.RequireVersion7(
            infrastructureConnectionId,
            nameof(infrastructureConnectionId));
        if (desiredRevision <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(desiredRevision));
        }

        if (!Enum.IsDefined(serviceOwnership))
        {
            throw new ArgumentOutOfRangeException(nameof(serviceOwnership));
        }

        DesiredRevision = desiredRevision;
        DesiredSpecificationHash = DomainGuard.Sha256(
            desiredSpecificationHash,
            nameof(desiredSpecificationHash));
        DesiredPreviewHash = DomainGuard.Sha256(desiredPreviewHash, nameof(desiredPreviewHash));
        DesiredStateHash = DomainGuard.Sha256(desiredStateHash, nameof(desiredStateHash));
        ObservedStateHash = DomainGuard.Sha256(observedStateHash, nameof(observedStateHash));
        MaterialHash = DomainGuard.Sha256(materialHash, nameof(materialHash));
        ArgumentNullException.ThrowIfNull(driftCodes);
        var normalizedDriftCodes = driftCodes.Distinct().Order().ToArray();
        if (normalizedDriftCodes.Any(code => !Enum.IsDefined(code)))
        {
            throw new ArgumentOutOfRangeException(nameof(driftCodes));
        }

        DriftCodes = Array.AsReadOnly(normalizedDriftCodes);
        ServiceOwnership = serviceOwnership;
        ObservedAt = UtcTime.Require(observedAt, nameof(observedAt));
        FreshUntil = ObservedAt.Add(FreshnessWindow);
        ObservationBucket = ObservedAt.UtcDateTime.Ticks / FreshnessWindow.Ticks;
    }

    public Guid Id { get; }
    public Guid PartnerAccountId { get; }
    public Guid CustomerAccountId { get; }
    public Guid ManagedEventInstanceId { get; }
    public Guid DeploymentId { get; }
    public Guid InfrastructureConnectionId { get; }
    public long DesiredRevision { get; }
    public string DesiredSpecificationHash { get; }
    public string DesiredPreviewHash { get; }
    public string DesiredStateHash { get; }
    public string ObservedStateHash { get; }
    public string MaterialHash { get; }
    public ReadOnlyCollection<ProviderReconciliationDriftCode> DriftCodes { get; private set; }
    public ProviderResourceOwnership ServiceOwnership { get; }
    public DateTimeOffset ObservedAt { get; }
    public DateTimeOffset FreshUntil { get; }
    public long ObservationBucket { get; }
    public bool IsIndeterminate => DriftCodes.Any(ProviderReconciliationEvidenceCodes.IsIndeterminate);
    public bool IsDrifted => DriftCodes.Any(code => !ProviderReconciliationEvidenceCodes.IsIndeterminate(code));
    public bool MatchesDesiredState => !IsIndeterminate && !IsDrifted;

    public static ProviderReconciliationSnapshot Create(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid managedEventInstanceId,
        Guid deploymentId,
        Guid infrastructureConnectionId,
        long desiredRevision,
        string desiredSpecificationHash,
        string desiredPreviewHash,
        string desiredStateHash,
        string observedStateHash,
        string materialHash,
        IEnumerable<ProviderReconciliationDriftCode> driftCodes,
        ProviderResourceOwnership serviceOwnership,
        DateTimeOffset observedAt) =>
        new(
            id,
            partnerAccountId,
            customerAccountId,
            managedEventInstanceId,
            deploymentId,
            infrastructureConnectionId,
            desiredRevision,
            desiredSpecificationHash,
            desiredPreviewHash,
            desiredStateHash,
            observedStateHash,
            materialHash,
            driftCodes,
            serviceOwnership,
            observedAt);

    public bool IsFreshAt(DateTimeOffset at)
    {
        UtcTime.RequireNotBefore(at, ObservedAt, nameof(at));
        return at <= FreshUntil;
    }
}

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
