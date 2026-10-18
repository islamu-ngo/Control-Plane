// ABOUTME: Defines typed Event deployment intent, preview, and revision models for the shared fleet UI.
// ABOUTME: Represents only the closed built-in schema and opaque secret references accepted by the API.

namespace Event.ControlPlane.Client.Contracts;

public enum ControlPlaneEventDeploymentMode
{
    SingleTenant = 1,
    MultiTenant = 2
}

public enum ControlPlaneInfrastructurePlacement
{
    ExistingManagedResources = 1,
    IsolatedProjectOnSharedServer = 2,
    DedicatedServer = 3
}

public enum ControlPlaneReleaseChannel
{
    Stable,
    Preview
}

public enum ControlPlaneResourceProfile
{
    Small,
    Standard,
    Large
}

public enum ControlPlaneKeycloakMode
{
    External,
    Managed
}

public enum ControlPlaneStorageMode
{
    LocalPersistent,
    S3Compatible
}

public enum ControlPlaneEmailMode
{
    Disabled,
    ExternalSmtp
}

public enum ControlPlaneBackupProfile
{
    Standard7Days,
    Extended30Days
}

public enum ControlPlaneLocationPrivacyErasureDurabilityMode
{
    ApplicationDatabase,
    RetainedAuthority
}

public enum ControlPlaneDeploymentStatus
{
    Draft,
    Active,
    Archived
}

public enum ControlPlaneDeploymentRevisionStatus
{
    Draft,
    Approved
}

public enum ControlPlaneDeploymentPreviewAction
{
    Create,
    Update,
    NoOp,
    Blocked
}

public enum ControlPlaneDeploymentPreviewRisk
{
    None,
    Low,
    Medium,
    High
}

public enum ControlPlaneDeploymentCompatibilityState
{
    Compatible,
    Warning,
    Blocked
}

public sealed record ControlPlaneSecretReferences(
    string DatabaseCredentials,
    string SetupToken,
    string KeycloakClientSecret,
    string? KeycloakAdmin,
    string? KeycloakDatabase,
    string? ObjectStorage,
    string? Smtp,
    string? Redis,
    string? LocationPrivacyAuthority = null);

public sealed record ControlPlaneDeploymentSpecification(
    int SchemaVersion,
    ControlPlaneEventDeploymentMode EventDeploymentMode,
    ControlPlaneInfrastructurePlacement InfrastructurePlacement,
    ControlPlaneReleaseChannel ReleaseChannel,
    string EventVersion,
    Uri PublicBaseUri,
    string TenantHostname,
    string? AdminHostname,
    string TargetServerUuid,
    string? ExistingProjectUuid,
    ControlPlaneResourceProfile ResourceProfile,
    ControlPlaneKeycloakMode KeycloakMode,
    Uri? ExternalKeycloakEndpoint,
    string? ExternalKeycloakRealm,
    ControlPlaneStorageMode StorageMode,
    Uri? ExternalStorageEndpoint,
    ControlPlaneEmailMode EmailMode,
    string? SmtpHost,
    int? SmtpPort,
    ControlPlaneBackupProfile BackupProfile,
    ControlPlaneSecretReferences Secrets,
    ControlPlaneLocationPrivacyErasureDurabilityMode LocationPrivacyErasureDurabilityMode =
        ControlPlaneLocationPrivacyErasureDurabilityMode.ApplicationDatabase);

public sealed record ControlPlaneDeploymentCreatePreviewRequest(
    Guid CustomerAccountId,
    Guid InfrastructureConnectionId,
    string DisplayName,
    ControlPlaneDeploymentSpecification Specification);

public sealed record ControlPlaneDeployment(
    Guid Id,
    Guid CustomerAccountId,
    Guid InfrastructureConnectionId,
    string DisplayName,
    ControlPlaneDeploymentStatus Status,
    long DesiredStateVersion,
    ControlPlaneDeploymentSpecification Specification,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links) : IControlPlaneHalResource;

public sealed record ControlPlaneDeploymentCompatibility(
    string Component,
    ControlPlaneDeploymentCompatibilityState State,
    string Code);

public sealed record ControlPlaneResourceAllocation(
    ControlPlaneResourceProfile Profile,
    int ApiCpuMillicores,
    int ApiMemoryMiB,
    int UiCpuMillicores,
    int UiMemoryMiB,
    int DatabaseCpuMillicores,
    int DatabaseMemoryMiB,
    int DatabaseStorageGiB,
    int RedisMemoryMiB,
    int BackupRetentionDays);

public sealed record ControlPlaneDeploymentPreviewStep(
    string ResourceKind,
    string ResourceKey,
    ControlPlaneDeploymentPreviewAction Action,
    ControlPlaneDeploymentPreviewRisk Risk,
    string ReasonCode,
    string? DesiredVersion,
    IReadOnlyList<string> SecretReferencePurposes,
    string RollbackCode);

public sealed record ControlPlaneDeploymentPreviewDocument(
    string SpecificationHash,
    ControlPlaneEventDeploymentMode EventDeploymentMode,
    ControlPlaneInfrastructurePlacement InfrastructurePlacement,
    ControlPlaneDeploymentPreviewRisk OverallRisk,
    ControlPlaneResourceAllocation ResourceAllocation,
    IReadOnlyList<ControlPlaneDeploymentCompatibility> Compatibility,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<ControlPlaneDeploymentPreviewStep> Steps,
    IReadOnlyList<string> RollbackNotes);

public sealed record ControlPlaneDeploymentRevision(
    Guid Id,
    Guid DeploymentId,
    long Revision,
    ControlPlaneDeploymentRevisionStatus Status,
    string SpecificationHash,
    string PreviewHash,
    bool HasBlockedSteps,
    ControlPlaneDeploymentPreviewDocument Preview,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ApprovedAt,
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links) : IControlPlaneHalResource;

public sealed record ControlPlaneDeploymentPreview(
    ControlPlaneDeployment Deployment,
    ControlPlaneDeploymentRevision Revision);

public enum ControlPlaneProvisioningOperationKind
{
    Provision,
    Reconcile,
    Restart,
    Redeploy,
    Upgrade,
    Backup
}

public enum ControlPlaneProvisioningOperationStatus
{
    Pending,
    Running,
    Succeeded,
    Failed,
    Cancelled
}

public enum ControlPlaneOperationReconciliationStatus
{
    NotStarted,
    Pending,
    InSync,
    Drifted,
    Unobservable
}

public enum ControlPlaneOperationAttemptStatus
{
    Running,
    Succeeded,
    Failed,
    Abandoned
}

public sealed record ControlPlaneOperationAttempt(
    Guid Id,
    int Number,
    string Step,
    ControlPlaneOperationAttemptStatus Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    string? ErrorCode,
    string? ExternalCorrelationReference);

public sealed record ControlPlaneProvisioningOperation(
    Guid Id,
    Guid? DeploymentId,
    Guid? ManagedEventInstanceId,
    ControlPlaneProvisioningOperationKind Kind,
    ControlPlaneProvisioningOperationStatus Status,
    long DesiredStateVersion,
    long? ApprovedRevision,
    string? SpecificationHash,
    string? DesiredStateHash,
    string? ObservedStateHash,
    string CurrentStep,
    ControlPlaneOperationReconciliationStatus ReconciliationStatus,
    DateTimeOffset? NextAttemptAt,
    DateTimeOffset? CancellationRequestedAt,
    string? TerminalErrorCode,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<ControlPlaneOperationAttempt> Attempts,
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links) : IControlPlaneHalResource;
