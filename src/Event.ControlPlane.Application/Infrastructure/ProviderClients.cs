// ABOUTME: Defines explicit Coolify and Event management capabilities needed by Control Plane use cases.
// ABOUTME: Keeps provider DTOs, arbitrary APIs, credentials, and Event business data outside Application contracts.

using System.Collections.Frozen;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Observability;

namespace Event.ControlPlane.Application.Infrastructure;

public static class CoolifyCapabilityNames
{
    public const int SnapshotVersion = 1;
    public const string VersionRead = "coolify.version.read";
    public const string TeamRead = "coolify.team.read";
    public const string ProjectsRead = "coolify.projects.read";
    public const string EnvironmentsRead = "coolify.environments.read";
    public const string ServicesRead = "coolify.services.read";
    public const string ServicesSensitiveRead = "coolify.services.sensitive.read";
    public const string DeploymentsRead = "coolify.deployments.read";
    public const string ServersRead = "coolify.servers.read";
    public const string ProjectsWrite = "coolify.projects.write";
    public const string EnvironmentsWrite = "coolify.environments.write";
    public const string ServicesWrite = "coolify.services.write";
    public const string DeploymentsTrigger = "coolify.deployments.trigger";
    public const string ResourcesStartStop = "coolify.resources.start_stop";
    public const string ServicesRestart = "coolify.services.restart";
    public const string ServicesRedeploy = "coolify.services.redeploy";

    internal static CoolifyTokenPermission RequiredPermission(string capability) =>
        capability switch
        {
            ServicesSensitiveRead => CoolifyTokenPermission.ReadSensitive,
            ProjectsWrite or EnvironmentsWrite or ServicesWrite => CoolifyTokenPermission.Write,
            DeploymentsTrigger or ResourcesStartStop or ServicesRestart or ServicesRedeploy =>
                CoolifyTokenPermission.Deploy,
            _ => CoolifyTokenPermission.Read
        };
}

public static class CoolifyConnectionCapabilityPolicy
{
    public static bool Supports(
        InfrastructureConnection connection,
        params string[] requiredCapabilities)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(requiredCapabilities);
        return connection.Status == InfrastructureConnectionStatus.Enabled
            && connection.LastValidationSucceeded == true
            && !string.IsNullOrWhiteSpace(connection.ProviderVersion)
            && connection.CapabilitySnapshotVersion == CoolifyCapabilityNames.SnapshotVersion
            && connection.CapabilitySnapshotObservedAt is not null
            && requiredCapabilities.Length > 0
            && requiredCapabilities.All(capability =>
                connection.Capabilities.Contains(capability, StringComparer.Ordinal));
    }
}

public sealed record CoolifyConnectionCapabilities
{
    public CoolifyConnectionCapabilities(
        string providerVersion,
        int snapshotVersion,
        IEnumerable<string> supportedValues)
    {
        ProviderVersion = providerVersion;
        SnapshotVersion = snapshotVersion;
        ArgumentNullException.ThrowIfNull(supportedValues);
        SupportedValues = supportedValues.ToFrozenSet(StringComparer.Ordinal);
    }

    public string ProviderVersion { get; }
    public int SnapshotVersion { get; }
    public IReadOnlySet<string> SupportedValues { get; }

    public IReadOnlySet<string> EffectiveFor(
        IReadOnlyCollection<CoolifyTokenPermission> declaredTokenPermissions)
    {
        ArgumentNullException.ThrowIfNull(declaredTokenPermissions);
        return SupportedValues
            .Where(capability => declaredTokenPermissions.Contains(
                CoolifyCapabilityNames.RequiredPermission(capability)))
            .ToFrozenSet(StringComparer.Ordinal);
    }
}

public sealed record CoolifyProjectSummary(int Id, string Uuid, string? Name);

public sealed record CoolifyEnvironmentSummary(
    int Id,
    string Uuid,
    string ProjectUuid,
    string? Name);

public sealed record CoolifyServiceSummary(
    int Id,
    string Uuid,
    string? Name,
    int EnvironmentId,
    int ServerId,
    string? ServiceType);

public sealed record CoolifyRunningDeploymentSummary(
    int Id,
    string DeploymentUuid,
    string ApplicationId,
    string Status,
    int? ServerId);

public sealed record CoolifyServerSummary(
    int Id,
    string Uuid,
    string? Name,
    bool? IsReachable,
    bool? IsUsable);

public sealed record CoolifyResourceReference(string Uuid);

public sealed record CoolifyServiceDomain(string ServiceName, string Url);

public sealed record CoolifyServiceDefinition(
    string ProjectUuid,
    string EnvironmentUuid,
    string ServerUuid,
    string Name,
    string Description,
    string DockerCompose,
    IReadOnlyList<CoolifyServiceDomain> Domains);

public sealed record CoolifyServiceEnvironmentVariable(
    string Key,
    string Value,
    bool IsSecret);

public sealed record EventStackManifest(
    string DockerCompose,
    IReadOnlyList<CoolifyServiceEnvironmentVariable> EnvironmentVariables,
    IReadOnlyList<CoolifyServiceDomain> Domains);

public sealed record CoolifyServiceStateObservation(
    string ObservedStateHash,
    IReadOnlyList<ProviderReconciliationDriftCode> DriftCodes)
{
    public bool IsIndeterminate => DriftCodes.Any(ProviderReconciliationEvidenceCodes.IsIndeterminate);
    public bool MatchesDesiredState => !IsIndeterminate && DriftCodes.Count == 0;
}

public interface IDeploymentSecretResolver
{
    Task<CommandResult<IReadOnlyDictionary<string, string>>> ResolveAsync(
        string reference,
        CancellationToken cancellationToken);
}

public interface IEventStackManifestBuilder
{
    Task<CommandResult<EventStackManifest>> BuildAsync(
        EventDeploymentSpecification specification,
        string resourcePrefix,
        CancellationToken cancellationToken);
}

public interface IControlPlaneRegistrationEndpoint
{
    Uri BaseUri { get; }
}

public interface ICoolifyClient
{
    Task<CommandResult<CoolifyConnectionCapabilities>> ValidateConnectionAsync(
        Uri endpoint,
        string teamReference,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<IReadOnlyList<CoolifyProjectSummary>>> ListProjectsAsync(
        Uri endpoint,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<IReadOnlyList<CoolifyEnvironmentSummary>>> ListEnvironmentsAsync(
        Uri endpoint,
        string projectUuid,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<IReadOnlyList<CoolifyServiceSummary>>> ListServicesAsync(
        Uri endpoint,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<IReadOnlyList<CoolifyRunningDeploymentSummary>>> ListRunningDeploymentsAsync(
        Uri endpoint,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<IReadOnlyList<CoolifyServerSummary>>> ListServersAsync(
        Uri endpoint,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<CoolifyResourceReference>> CreateProjectAsync(
        Uri endpoint,
        string name,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<CoolifyResourceReference>> CreateEnvironmentAsync(
        Uri endpoint,
        string projectUuid,
        string name,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<CoolifyResourceReference>> CreateServiceAsync(
        Uri endpoint,
        CoolifyServiceDefinition definition,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<CoolifyResourceReference>> UpdateServiceAsync(
        Uri endpoint,
        string serviceUuid,
        CoolifyServiceDefinition definition,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<bool>> UpdateServiceEnvironmentAsync(
        Uri endpoint,
        string serviceUuid,
        IReadOnlyList<CoolifyServiceEnvironmentVariable> variables,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<bool>> StartServiceAsync(
        Uri endpoint,
        string serviceUuid,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<bool>> RedeployServiceAsync(
        Uri endpoint,
        string serviceUuid,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<bool>> RestartServiceAsync(
        Uri endpoint,
        string serviceUuid,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);

    Task<CommandResult<CoolifyServiceStateObservation>> ObserveServiceStateAsync(
        Uri endpoint,
        string serviceUuid,
        CoolifyServiceDefinition definition,
        IReadOnlyList<CoolifyServiceEnvironmentVariable> variables,
        ConnectorCredentialReference credentialReference,
        CancellationToken cancellationToken);
}

public sealed record EventInstanceStatus(
    Guid EventInstanceId,
    EventDeploymentMode DeploymentMode,
    string EventVersion,
    string ManagementApiVersion,
    string RegistrationState,
    InstanceHealthState HealthState,
    DateTimeOffset ObservedAt);

public sealed record EventUpgradeBlocker(string Code, string Message);

public sealed record EventUpgradePreflight(
    Guid ManagedInstanceId,
    Guid EventInstanceId,
    EventDeploymentMode DeploymentMode,
    string CurrentEventVersion,
    string TargetEventVersion,
    string CurrentManagementApiVersion,
    string TargetManagementApiVersion,
    string RegistrationState,
    InstanceHealthState HealthState,
    bool Ready,
    IReadOnlyList<EventUpgradeBlocker> Blockers,
    DateTimeOffset ObservedAt);

public sealed record EventUpgradePostflight(
    Guid ManagedInstanceId,
    Guid EventInstanceId,
    EventDeploymentMode DeploymentMode,
    string CurrentEventVersion,
    string ExpectedEventVersion,
    string CurrentManagementApiVersion,
    string ExpectedManagementApiVersion,
    string RegistrationState,
    InstanceHealthState HealthState,
    bool Verified,
    IReadOnlyList<EventUpgradeBlocker> Blockers,
    DateTimeOffset ObservedAt);

public static class EventManagementCapabilityNames
{
    public const string InstanceRegistration = "instance.registration";
    public const string InstanceRead = "instance.read";
    public const string InstanceHealthRead = "instance.health.read";
    public const string InstanceVersionRead = "instance.version.read";
    public const string InstanceUpgradePreflight = "instance.upgrade.preflight";
    public const string InstanceUpgradePostflight = "instance.upgrade.postflight";
    public const string DirectionalCredentials = "credentials.directional";
    public const string TenantProvision = "tenant.provision";
    public const string TenantProvisionStatus = "tenant.provision.status";
    public const string TenantProvisionCancel = "tenant.provision.cancel";

    public static readonly IReadOnlySet<string> Known = new[]
    {
        InstanceRegistration,
        InstanceRead,
        InstanceHealthRead,
        InstanceVersionRead,
        InstanceUpgradePreflight,
        InstanceUpgradePostflight,
        DirectionalCredentials,
        TenantProvision,
        TenantProvisionStatus,
        TenantProvisionCancel
    }.ToFrozenSet(StringComparer.Ordinal);
}

public sealed record EventTenantProvisioningCapacity(
    int MaximumTenants,
    int ActiveTenants,
    int ReservedOperations,
    int AvailableSlots,
    bool ProvisioningAvailable,
    string? BlockerCode);

public sealed record EventManagementCapabilities(
    string ManagementApiVersion,
    string EventVersion,
    EventDeploymentMode DeploymentMode,
    Guid EventInstanceId,
    string RegistrationState,
    IReadOnlySet<string> Capabilities,
    EventTenantProvisioningCapacity? TenantProvisioningCapacity);

public sealed record EventTenantExternalIdentity(
    string IdentityProvider,
    string Subject,
    string Email,
    string FirstName,
    string LastName,
    string? DisplayName,
    bool EmailVerified);

public sealed record EventTenantAdministratorInvitation(
    string Email,
    string FirstName,
    string LastName,
    string? DisplayName);

public sealed record EventTenantAdministrator(
    EventTenantExternalIdentity? ExternalIdentity,
    EventTenantAdministratorInvitation? Invitation);

public sealed record EventTenantQuota(string Key, long Limit);

public sealed record EventTenantPlan(
    string Key,
    Guid VersionId,
    IReadOnlyList<EventTenantQuota> Quotas);

public sealed record EventTenantDomainIntent(string? Subdomain, string? CustomDomain);

public sealed record EventTenantBrandingIntent(
    string? DisplayName,
    Uri? LogoUrl,
    Uri? FaviconUrl,
    Uri? CustomCssUrl);

public sealed record EventTenantInitialSetting(string Key, string JsonValue);

public sealed record EventTenantProvisioningCallback(
    string? CorrelationId,
    string? CallbackReference);

public sealed record EventTenantProvisioningBlocker(string Code, string Message);

public sealed record EventTenantResolvedSetting(string Key, string JsonValue, bool IsLocked);

public sealed record EventTenantProvisioningPreflight(
    int SchemaVersion,
    string ManagementApiVersion,
    string EventVersion,
    Guid ManagedInstanceId,
    Guid? EventInstanceId,
    EventDeploymentMode DeploymentMode,
    string RegistrationState,
    string NormalizedRequestHash,
    string TenantSlug,
    bool Ready,
    bool RequiresSchedulingRevalidation,
    IReadOnlyList<EventTenantProvisioningBlocker> Blockers,
    EventTenantProvisioningCapacity? Capacity,
    EventTenantPlan? ResolvedPlan,
    IReadOnlyList<string> AcceptedModules,
    EventTenantDomainIntent? AcceptedDomain,
    EventTenantBrandingIntent? AcceptedBranding,
    IReadOnlyList<EventTenantResolvedSetting> AcceptedSettings,
    string? CorrelationId,
    DateTimeOffset AssessedAt);

public sealed record EventTenantProvisioningRequest(
    string ExternalRequestId,
    string ExternalCustomerReference,
    string TenantName,
    string TenantSlug,
    EventTenantAdministrator Administrator,
    EventTenantPlan Plan,
    IReadOnlyList<string> ApprovedModules,
    EventTenantDomainIntent? Domain,
    EventTenantBrandingIntent? Branding,
    IReadOnlyList<EventTenantInitialSetting> InitialSettings,
    EventTenantProvisioningCallback? Callback);

public enum EventTenantProvisioningStatus
{
    Pending = 1,
    Processing = 2,
    Succeeded = 3,
    Failed = 4,
    Cancelled = 5
}

public sealed record EventTenantProvisioningOperation(
    Guid OperationId,
    string ExternalRequestId,
    string ExternalCustomerReference,
    string TenantSlug,
    EventTenantProvisioningStatus Status,
    Guid? TenantId,
    Guid? TenantAdministratorUserId,
    string? FailureCode,
    string? CorrelationId,
    bool CanCancel,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? FailedAt,
    DateTimeOffset? CancelledAt);

public sealed record EventMachineCredential(
    string KeyId,
    MachineCredentialReference Reference);

public interface IEventManagementClient
{
    Task<CommandResult<EventInstanceStatus>> GetStatusAsync(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        CancellationToken cancellationToken);

    Task<CommandResult<EventUpgradePreflight>> GetUpgradePreflightAsync(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        string targetEventVersion,
        string targetManagementApiVersion,
        CancellationToken cancellationToken);

    Task<CommandResult<EventUpgradePostflight>> GetUpgradePostflightAsync(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        string expectedEventVersion,
        string expectedManagementApiVersion,
        CancellationToken cancellationToken);

    Task<CommandResult<EventManagementCapabilities>> GetCapabilitiesAsync(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        CancellationToken cancellationToken);

    Task<CommandResult<EventTenantProvisioningPreflight>> EvaluateTenantProvisioningPreflightAsync(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        EventTenantProvisioningRequest request,
        CancellationToken cancellationToken);

    Task<CommandResult<EventTenantProvisioningOperation>> ProvisionTenantAsync(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        EventTenantProvisioningRequest request,
        CancellationToken cancellationToken);

    Task<CommandResult<EventTenantProvisioningOperation>> GetTenantProvisioningOperationAsync(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        Guid operationId,
        CancellationToken cancellationToken);

    Task<CommandResult<EventTenantProvisioningOperation>> CancelTenantProvisioningOperationAsync(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        Guid operationId,
        CancellationToken cancellationToken);
}
