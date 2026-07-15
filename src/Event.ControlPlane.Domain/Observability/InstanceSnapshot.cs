// ABOUTME: Captures an immutable bounded health and compatibility observation for one managed instance.
// ABOUTME: Preserves observation freshness without storing Event business payloads.

using Event.ControlPlane.Domain.Common;
using Event.ControlPlane.Domain.Deployments;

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
