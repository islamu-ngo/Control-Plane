// ABOUTME: Defines secret-safe Coolify connection and discovery models for the shared fleet UI.
// ABOUTME: Keeps plaintext credentials confined to redacted write requests and outside read projections.

namespace Event.ControlPlane.Client.Contracts;

public enum ControlPlaneInfrastructureConnectionStatus
{
    Enabled,
    Disabled,
    Revoked
}

public enum ControlPlaneCoolifyTokenPermission
{
    Read,
    ReadSensitive,
    Write,
    Deploy
}

public static class ControlPlaneCoolifyCapabilityNames
{
    public const string ServicesRestart = "coolify.services.restart";
    public const string ServicesRedeploy = "coolify.services.redeploy";
}

public sealed record ControlPlaneCoolifyConnection(
    Guid Id,
    Uri Endpoint,
    string TeamReference,
    ControlPlaneInfrastructureConnectionStatus Status,
    DateTimeOffset? LastValidatedAt,
    DateTimeOffset? LastSuccessfulValidationAt,
    bool? LastValidationSucceeded,
    string? LastValidationErrorCode,
    string? ProviderVersion,
    int? CapabilitySnapshotVersion,
    DateTimeOffset? CapabilitySnapshotObservedAt,
    IReadOnlyList<ControlPlaneCoolifyTokenPermission> DeclaredTokenPermissions,
    IReadOnlyList<string> Capabilities,
    DateTimeOffset UpdatedAt,
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links) : IControlPlaneHalResource;

public sealed record ControlPlaneCoolifyConnectionCreateRequest(
    Uri Endpoint,
    string TeamReference,
    IReadOnlyList<ControlPlaneCoolifyTokenPermission> TokenPermissions,
    string Credential)
{
    public override string ToString() =>
        $"{nameof(ControlPlaneCoolifyConnectionCreateRequest)} {{ Credential = [REDACTED] }}";
}

public sealed record ControlPlaneCoolifyCredentialRotationRequest(
    IReadOnlyList<ControlPlaneCoolifyTokenPermission> TokenPermissions,
    string Credential)
{
    public override string ToString() =>
        $"{nameof(ControlPlaneCoolifyCredentialRotationRequest)} {{ Credential = [REDACTED] }}";
}

public sealed record ControlPlaneCoolifyProject(int Id, string Uuid, string? Name);

public sealed record ControlPlaneCoolifyEnvironment(
    int Id,
    string Uuid,
    string ProjectUuid,
    string? Name);

public sealed record ControlPlaneCoolifyService(
    int Id,
    string Uuid,
    string? Name,
    int EnvironmentId,
    int ServerId,
    string? ServiceType);

public sealed record ControlPlaneCoolifyRunningDeployment(
    int Id,
    string DeploymentUuid,
    string ApplicationId,
    string Status,
    int? ServerId);

public sealed record ControlPlaneCoolifyServer(
    int Id,
    string Uuid,
    string? Name,
    bool? IsReachable,
    bool? IsUsable);
