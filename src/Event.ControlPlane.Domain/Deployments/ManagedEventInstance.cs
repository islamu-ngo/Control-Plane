// ABOUTME: Models the registered operational identity and trust state of a managed Event instance.
// ABOUTME: Keeps observed registration and compatibility separate from deployment desired state.

using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Deployments;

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
