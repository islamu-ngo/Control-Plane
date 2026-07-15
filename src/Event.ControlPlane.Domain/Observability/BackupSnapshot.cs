// ABOUTME: Captures one immutable provider backup observation for a managed Event instance.
// ABOUTME: Enforces terminal completion timing, bounded size, and redacted failure evidence.

using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Observability;

public enum BackupSnapshotStatus
{
    Pending,
    Running,
    Succeeded,
    Failed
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
