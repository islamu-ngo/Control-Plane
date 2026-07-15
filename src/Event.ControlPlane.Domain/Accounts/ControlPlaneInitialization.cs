// ABOUTME: Models the single permanently closable Control Plane initialization state.
// ABOUTME: Records the first owning operator without exposing a runtime reopen transition.

using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Accounts;

public sealed class ControlPlaneInitialization
{
    public const int SingletonId = 1;

    private ControlPlaneInitialization()
    {
    }

    public int Id { get; private set; }
    public bool IsClosed { get; private set; }
    public Guid? ClosedByOperatorAccountId { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public long Revision { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static ControlPlaneInitialization CreateOpen(DateTimeOffset createdAt)
    {
        var timestamp = UtcTime.Require(createdAt, nameof(createdAt));
        return new ControlPlaneInitialization
        {
            Id = SingletonId,
            Revision = 1,
            CreatedAt = timestamp,
            UpdatedAt = timestamp
        };
    }

    public void Close(Guid operatorAccountId, DateTimeOffset changedAt)
    {
        if (IsClosed)
        {
            throw new InvalidOperationException("Control Plane initialization is already closed.");
        }

        var timestamp = UtcTime.Require(changedAt, nameof(changedAt));
        UtcTime.RequireNotBefore(timestamp, UpdatedAt, nameof(changedAt));
        ClosedByOperatorAccountId = DomainIdentity.RequireVersion7(
            operatorAccountId,
            nameof(operatorAccountId));
        IsClosed = true;
        ClosedAt = timestamp;
        UpdatedAt = timestamp;
        Revision = checked(Revision + 1);
    }
}
