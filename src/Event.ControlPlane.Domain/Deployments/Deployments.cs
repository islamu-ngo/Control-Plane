// ABOUTME: Models versioned Event deployment intent and the registered operational identity it creates.
// ABOUTME: Keeps desired state typed, deployment-bound, and separate from observed trust and compatibility state.

using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Deployments;

public enum EventDeploymentStatus
{
    Draft,
    Active,
    Archived
}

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

public enum InstanceRegistrationState
{
    Pending,
    Registered,
    Revoked
}

public enum InstanceTrustState
{
    Untrusted,
    Trusted,
    Revoked
}

public enum InstanceCompatibilityState
{
    Unknown,
    Compatible,
    UpgradeRequired,
    Unsupported
}

public enum ManagedEventInstanceOrigin
{
    Provisioned,
    Adopted
}

public enum ManagedEventEnvironment
{
    Production,
    Staging
}

public sealed class ManagedEventInstance
{
    private ManagedEventInstance()
    {
        DisplayName = null!;
        PublicEndpoint = null!;
    }

    private ManagedEventInstance(
        Guid id,
        Guid customerAccountId,
        Guid? deploymentId,
        string displayName,
        EventDeploymentMode eventDeploymentMode,
        ManagedEventEnvironment environment,
        ManagedEventInstanceOrigin origin,
        Uri publicEndpoint,
        DateTimeOffset createdAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        CustomerAccountId = DomainIdentity.RequireVersion7(customerAccountId, nameof(customerAccountId));
        DeploymentId = deploymentId is null
            ? null
            : DomainIdentity.RequireVersion7(deploymentId.Value, nameof(deploymentId));
        if (!Enum.IsDefined(eventDeploymentMode)
            || !Enum.IsDefined(environment)
            || !Enum.IsDefined(origin))
        {
            throw new ArgumentOutOfRangeException(nameof(eventDeploymentMode));
        }

        if (origin == ManagedEventInstanceOrigin.Provisioned && DeploymentId is null
            || origin == ManagedEventInstanceOrigin.Adopted && DeploymentId is not null)
        {
            throw new ArgumentException("Instance origin and deployment provenance do not match.", nameof(origin));
        }

        DisplayName = DomainGuard.Required(displayName, 200, nameof(displayName));
        EventDeploymentMode = eventDeploymentMode;
        Environment = environment;
        Origin = origin;
        PublicEndpoint = SpecificationGuard.HttpsEndpoint(
            publicEndpoint,
            true,
            nameof(publicEndpoint));
        CreatedAt = UtcTime.Require(createdAt, nameof(createdAt));
        UpdatedAt = CreatedAt;
        RegistrationState = InstanceRegistrationState.Pending;
        TrustState = InstanceTrustState.Untrusted;
        CompatibilityState = InstanceCompatibilityState.Unknown;
    }

    public Guid Id { get; }
    public Guid CustomerAccountId { get; }
    public Guid? DeploymentId { get; }
    public string DisplayName { get; }
    public EventDeploymentMode EventDeploymentMode { get; }
    public ManagedEventEnvironment Environment { get; }
    public ManagedEventInstanceOrigin Origin { get; }
    public Uri PublicEndpoint { get; }
    public Uri? ManagementEndpoint { get; private set; }
    public Guid? EventInstanceId { get; private set; }
    public string? EventVersion { get; private set; }
    public string? ManagementApiVersion { get; private set; }
    public Guid? RegistrationAttemptId { get; private set; }
    public string? RegistrationRequestHash { get; private set; }
    public InstanceRegistrationState RegistrationState { get; private set; }
    public InstanceTrustState TrustState { get; private set; }
    public InstanceCompatibilityState CompatibilityState { get; private set; }
    public DateTimeOffset? RegisteredAt { get; private set; }
    public DateTimeOffset? CompatibilityCheckedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static ManagedEventInstance CreatePendingProvisioned(
        Guid id,
        Guid customerAccountId,
        Guid deploymentId,
        string displayName,
        EventDeploymentMode eventDeploymentMode,
        ManagedEventEnvironment environment,
        Uri publicEndpoint,
        DateTimeOffset createdAt) =>
        new(
            id,
            customerAccountId,
            deploymentId,
            displayName,
            eventDeploymentMode,
            environment,
            ManagedEventInstanceOrigin.Provisioned,
            publicEndpoint,
            createdAt);

    public static ManagedEventInstance CreateAdopted(
        Guid id,
        Guid customerAccountId,
        string displayName,
        EventDeploymentMode eventDeploymentMode,
        ManagedEventEnvironment environment,
        Uri publicEndpoint,
        DateTimeOffset createdAt) =>
        new(
            id,
            customerAccountId,
            null,
            displayName,
            eventDeploymentMode,
            environment,
            ManagedEventInstanceOrigin.Adopted,
            publicEndpoint,
            createdAt);

    public void Register(
        Uri managementEndpoint,
        Guid eventInstanceId,
        string eventVersion,
        string managementApiVersion,
        Guid registrationAttemptId,
        string registrationRequestHash,
        DateTimeOffset registeredAt)
    {
        EnsureNotRevoked();
        UtcTime.RequireNotBefore(registeredAt, UpdatedAt, nameof(registeredAt));
        if (RegistrationState != InstanceRegistrationState.Pending)
        {
            throw new InvalidOperationException("The instance has already been registered.");
        }

        var normalizedManagementEndpoint = SpecificationGuard.HttpsEndpoint(
            managementEndpoint,
            false,
            nameof(managementEndpoint));
        if (!string.Equals(normalizedManagementEndpoint.Host, PublicEndpoint.Host, StringComparison.OrdinalIgnoreCase)
            || normalizedManagementEndpoint.Port != PublicEndpoint.Port)
        {
            throw new ArgumentException(
                "The management endpoint must use the managed Event instance origin.",
                nameof(managementEndpoint));
        }

        ManagementEndpoint = normalizedManagementEndpoint;
        EventInstanceId = DomainIdentity.RequireVersion7(eventInstanceId, nameof(eventInstanceId));
        EventVersion = DomainGuard.Required(eventVersion, 100, nameof(eventVersion));
        ManagementApiVersion = DomainGuard.Required(managementApiVersion, 50, nameof(managementApiVersion));
        RegistrationAttemptId = DomainIdentity.RequireVersion7(
            registrationAttemptId,
            nameof(registrationAttemptId));
        RegistrationRequestHash = DomainGuard.Sha256(
            registrationRequestHash,
            nameof(registrationRequestHash));
        RegistrationState = InstanceRegistrationState.Registered;
        TrustState = InstanceTrustState.Trusted;
        RegisteredAt = registeredAt;
        UpdatedAt = registeredAt;
    }

    public bool MatchesRegistrationReceipt(Guid registrationAttemptId, string registrationRequestHash) =>
        RegistrationState == InstanceRegistrationState.Registered
        && RegistrationAttemptId == registrationAttemptId
        && string.Equals(
            RegistrationRequestHash,
            DomainGuard.Sha256(registrationRequestHash, nameof(registrationRequestHash)),
            StringComparison.Ordinal);

    public void RecordCompatibility(
        string eventVersion,
        InstanceCompatibilityState compatibilityState,
        DateTimeOffset checkedAt)
    {
        EnsureTrusted();
        UtcTime.RequireNotBefore(checkedAt, UpdatedAt, nameof(checkedAt));
        if (compatibilityState == InstanceCompatibilityState.Unknown)
        {
            throw new ArgumentException("A compatibility check must have a conclusive state.", nameof(compatibilityState));
        }

        EventVersion = DomainGuard.Required(eventVersion, 100, nameof(eventVersion));
        CompatibilityState = compatibilityState;
        CompatibilityCheckedAt = checkedAt;
        UpdatedAt = checkedAt;
    }

    public void RevokeTrust(DateTimeOffset revokedAt)
    {
        UtcTime.RequireNotBefore(revokedAt, UpdatedAt, nameof(revokedAt));
        EnsureNotRevoked();
        RegistrationState = InstanceRegistrationState.Revoked;
        TrustState = InstanceTrustState.Revoked;
        CompatibilityState = InstanceCompatibilityState.Unknown;
        UpdatedAt = revokedAt;
    }

    private void EnsureTrusted()
    {
        if (RegistrationState != InstanceRegistrationState.Registered
            || TrustState != InstanceTrustState.Trusted)
        {
            throw new InvalidOperationException("The instance must be registered and trusted.");
        }
    }

    private void EnsureNotRevoked()
    {
        if (RegistrationState == InstanceRegistrationState.Revoked
            || TrustState == InstanceTrustState.Revoked)
        {
            throw new InvalidOperationException("Instance trust has been revoked.");
        }
    }
}
