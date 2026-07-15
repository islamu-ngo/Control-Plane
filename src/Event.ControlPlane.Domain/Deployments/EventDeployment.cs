// ABOUTME: Models versioned desired state for an Event deployment owned by one customer.
// ABOUTME: Keeps deployment intent typed and separate from observed instance trust state.

using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Deployments;

public sealed class EventDeployment
{
    private EventDeployment()
    {
        DisplayName = null!;
        DesiredState = null!;
    }

    private EventDeployment(
        Guid id,
        Guid customerAccountId,
        Guid infrastructureConnectionId,
        string displayName,
        EventDeploymentSpecification desiredState,
        DateTimeOffset createdAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        CustomerAccountId = DomainIdentity.RequireVersion7(customerAccountId, nameof(customerAccountId));
        InfrastructureConnectionId = DomainIdentity.RequireVersion7(
            infrastructureConnectionId,
            nameof(infrastructureConnectionId));
        DisplayName = DomainGuard.Required(displayName, 200, nameof(displayName));
        DesiredState = desiredState ?? throw new ArgumentNullException(nameof(desiredState));
        DesiredStateVersion = 1;
        Status = EventDeploymentStatus.Draft;
        CreatedAt = UtcTime.Require(createdAt, nameof(createdAt));
        UpdatedAt = CreatedAt;
    }

    public Guid Id { get; }
    public Guid CustomerAccountId { get; }
    public Guid InfrastructureConnectionId { get; }
    public string DisplayName { get; private set; }
    public EventDeploymentSpecification DesiredState { get; private set; }
    public long DesiredStateVersion { get; private set; }
    public EventDeploymentStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static EventDeployment Create(
        Guid id,
        Guid customerAccountId,
        Guid infrastructureConnectionId,
        string displayName,
        EventDeploymentSpecification desiredState,
        DateTimeOffset createdAt) =>
        new(
            id,
            customerAccountId,
            infrastructureConnectionId,
            displayName,
            desiredState,
            createdAt);

    public bool UpdateDesiredState(
        EventDeploymentSpecification desiredState,
        DateTimeOffset changedAt)
    {
        ArgumentNullException.ThrowIfNull(desiredState);
        EnsureMutable(changedAt);
        if (DesiredState == desiredState)
        {
            return false;
        }

        DesiredState = desiredState;
        DesiredStateVersion = checked(DesiredStateVersion + 1);
        UpdatedAt = changedAt;
        return true;
    }

    public void Rename(string displayName, DateTimeOffset changedAt)
    {
        EnsureMutable(changedAt);
        DisplayName = DomainGuard.Required(displayName, 200, nameof(displayName));
        UpdatedAt = changedAt;
    }

    public void Activate(DateTimeOffset changedAt)
    {
        EnsureMutable(changedAt);
        Status = EventDeploymentStatus.Active;
        UpdatedAt = changedAt;
    }

    public void Archive(DateTimeOffset changedAt)
    {
        UtcTime.RequireNotBefore(changedAt, UpdatedAt, nameof(changedAt));
        if (Status == EventDeploymentStatus.Archived)
        {
            throw new InvalidOperationException("The deployment is already archived.");
        }

        Status = EventDeploymentStatus.Archived;
        UpdatedAt = changedAt;
    }

    private void EnsureMutable(DateTimeOffset changedAt)
    {
        UtcTime.RequireNotBefore(changedAt, UpdatedAt, nameof(changedAt));
        if (Status == EventDeploymentStatus.Archived)
        {
            throw new InvalidOperationException("An archived deployment cannot be changed.");
        }
    }
}
