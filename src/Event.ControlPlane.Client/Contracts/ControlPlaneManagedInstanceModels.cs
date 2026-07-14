// ABOUTME: Defines host-neutral managed Event instance, health, registration, and provider-binding models.
// ABOUTME: Preserves API-supplied HAL affordances so the dashboard never infers operator authority.

namespace Event.ControlPlane.Client.Contracts;

public enum ControlPlaneManagedEventEnvironment
{
    Production,
    Staging
}

public enum ControlPlaneManagedEventInstanceOrigin
{
    Provisioned,
    Adopted
}

public enum ControlPlaneInstanceRegistrationState
{
    Pending,
    Registered,
    Revoked
}

public enum ControlPlaneInstanceTrustState
{
    Untrusted,
    Trusted,
    Revoked
}

public enum ControlPlaneInstanceCompatibilityState
{
    Unknown,
    Compatible,
    UpgradeRequired,
    Unsupported
}

public enum ControlPlaneInstanceHealthState
{
    Unknown,
    Healthy,
    Degraded,
    Unavailable
}

public enum ControlPlaneOperationalCapabilityState
{
    Available,
    Unavailable,
    ManualActionRequired
}

public enum ControlPlaneIncidentSeverity
{
    Low,
    Medium,
    High,
    Critical
}

public enum ControlPlaneIncidentStatus
{
    Open,
    Acknowledged,
    Resolved
}

public enum ControlPlaneProviderResourceKind
{
    Server,
    Project,
    Environment,
    Service,
    Database
}

public enum ControlPlaneProviderResourceRole
{
    Placement,
    Runtime,
    Data
}

public enum ControlPlaneProviderResourceOwnership
{
    PreExisting,
    CreatedByControlPlane
}

public sealed record ControlPlaneManagedEventInstanceSummary(
    Guid Id,
    Guid CustomerAccountId,
    string DisplayName,
    ControlPlaneEventDeploymentMode EventDeploymentMode,
    ControlPlaneManagedEventEnvironment Environment,
    ControlPlaneManagedEventInstanceOrigin Origin,
    Uri PublicEndpoint,
    string? EventVersion,
    ControlPlaneInstanceRegistrationState RegistrationState,
    ControlPlaneInstanceTrustState TrustState,
    ControlPlaneInstanceCompatibilityState CompatibilityState,
    DateTimeOffset UpdatedAt,
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links) : IControlPlaneHalResource;

public sealed record ControlPlaneManagedEventInstanceHealth(
    ControlPlaneInstanceHealthState HealthState,
    ControlPlaneInstanceCompatibilityState CompatibilityState,
    string EventVersion,
    DateTimeOffset ObservedAt,
    DateTimeOffset ReceivedAt);

public sealed record ControlPlaneProviderResourceBinding(
    Guid Id,
    Guid InfrastructureConnectionId,
    ControlPlaneProviderResourceKind Kind,
    ControlPlaneProviderResourceRole Role,
    string ExternalReference,
    ControlPlaneProviderResourceOwnership Ownership,
    DateTimeOffset FirstObservedAt,
    DateTimeOffset LastObservedAt);

public sealed record ControlPlaneOperationalCapability(
    string Capability,
    ControlPlaneOperationalCapabilityState State,
    string ReasonCode,
    string Description,
    Uri? DeepLink);

public sealed record ControlPlaneOperationalWarning(
    string Code,
    ControlPlaneIncidentSeverity Severity,
    string Message,
    DateTimeOffset? ObservedAt);

public sealed record ControlPlaneOperationalIncident(
    Guid Id,
    string Code,
    ControlPlaneIncidentSeverity Severity,
    ControlPlaneIncidentStatus Status,
    string Title,
    DateTimeOffset OpenedAt,
    DateTimeOffset UpdatedAt);

public sealed record ControlPlaneOperationalEvent(
    string Category,
    string Code,
    string State,
    string? DetailCode,
    Guid? OperationId,
    DateTimeOffset OccurredAt);

public sealed record ControlPlaneManagedEventInstance(
    Guid Id,
    Guid CustomerAccountId,
    Guid? DeploymentId,
    string DisplayName,
    ControlPlaneEventDeploymentMode EventDeploymentMode,
    ControlPlaneManagedEventEnvironment Environment,
    ControlPlaneManagedEventInstanceOrigin Origin,
    Uri PublicEndpoint,
    Uri? ManagementEndpoint,
    Guid? EventInstanceId,
    string? EventVersion,
    string? ManagementApiVersion,
    ControlPlaneInstanceRegistrationState RegistrationState,
    ControlPlaneInstanceTrustState TrustState,
    ControlPlaneInstanceCompatibilityState CompatibilityState,
    IReadOnlyList<ControlPlaneProviderResourceBinding> ProviderBindings,
    ControlPlaneManagedEventInstanceHealth? LatestHealth,
    IReadOnlyList<ControlPlaneOperationalCapability> OperationalCapabilities,
    IReadOnlyList<ControlPlaneOperationalWarning> OperationalWarnings,
    IReadOnlyList<ControlPlaneOperationalIncident> Incidents,
    IReadOnlyList<ControlPlaneOperationalEvent> OperationalEvents,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links) : IControlPlaneHalResource;

public sealed record ControlPlaneManagedInstanceRegistrationChallenge(
    Guid ManagedEventInstanceId,
    string RegistrationToken,
    DateTimeOffset ExpiresAt,
    IReadOnlyDictionary<string, string> EnvironmentVariables,
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links) : IControlPlaneHalResource;

public sealed record ControlPlaneManagedEventInstanceStatus(
    Guid ManagedEventInstanceId,
    Guid EventInstanceId,
    ControlPlaneEventDeploymentMode DeploymentMode,
    string EventVersion,
    string ManagementApiVersion,
    ControlPlaneInstanceCompatibilityState CompatibilityState,
    ControlPlaneInstanceHealthState HealthState,
    DateTimeOffset ObservedAt,
    DateTimeOffset RefreshedAt,
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links) : IControlPlaneHalResource;
