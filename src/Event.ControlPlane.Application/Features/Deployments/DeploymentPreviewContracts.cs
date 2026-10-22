// ABOUTME: Defines authorized Event deployment preview commands and stable secret-safe result contracts.
// ABOUTME: Exposes typed Event intent, deterministic diffs, and revision hashes without provider DTOs or secret values.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Domain.Deployments;
using MediatR;

namespace Event.ControlPlane.Application.Features.Deployments;

public enum DeploymentPreviewAction
{
    Create,
    Update,
    NoOp,
    Blocked
}

public enum DeploymentPreviewRisk
{
    None,
    Low,
    Medium,
    High
}

public enum DeploymentCompatibilityState
{
    Compatible,
    Warning,
    Blocked
}

public sealed record DeploymentCompatibility(
    string Component,
    DeploymentCompatibilityState State,
    string Code);

public sealed record EventResourceAllocation(
    EventResourceProfile Profile,
    int ApiCpuMillicores,
    int ApiMemoryMiB,
    int UiCpuMillicores,
    int UiMemoryMiB,
    int DatabaseCpuMillicores,
    int DatabaseMemoryMiB,
    int DatabaseStorageGiB,
    int RedisMemoryMiB,
    int BackupRetentionDays);

public sealed record DeploymentPreviewStep(
    string ResourceKind,
    string ResourceKey,
    DeploymentPreviewAction Action,
    DeploymentPreviewRisk Risk,
    string ReasonCode,
    string? DesiredVersion,
    IReadOnlyList<string> SecretReferencePurposes,
    string RollbackCode);

public sealed record DeploymentPreviewDocument(
    string SpecificationHash,
    EventDeploymentMode EventDeploymentMode,
    InfrastructurePlacement InfrastructurePlacement,
    DeploymentPreviewRisk OverallRisk,
    EventResourceAllocation ResourceAllocation,
    IReadOnlyList<DeploymentCompatibility> Compatibility,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<DeploymentPreviewStep> Steps,
    IReadOnlyList<string> RollbackNotes)
{
    public bool HasBlockedSteps => Steps.Any(step => step.Action == DeploymentPreviewAction.Blocked)
        || Compatibility.Any(item => item.State == DeploymentCompatibilityState.Blocked);
}

public sealed record EventDeploymentView(
    Guid Id,
    Guid CustomerAccountId,
    Guid InfrastructureConnectionId,
    string DisplayName,
    EventDeploymentStatus Status,
    long DesiredStateVersion,
    EventDeploymentSpecification Specification,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    internal static EventDeploymentView From(EventDeployment deployment) =>
        new(
            deployment.Id,
            deployment.CustomerAccountId,
            deployment.InfrastructureConnectionId,
            deployment.DisplayName,
            deployment.Status,
            deployment.DesiredStateVersion,
            deployment.DesiredState,
            deployment.CreatedAt,
            deployment.UpdatedAt);
}

public sealed record EventDeploymentRevisionView(
    Guid Id,
    Guid DeploymentId,
    long Revision,
    EventDeploymentRevisionStatus Status,
    string SpecificationHash,
    string PreviewHash,
    bool HasBlockedSteps,
    bool CanProvision,
    DeploymentPreviewDocument Preview,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ApprovedAt);

public sealed record EventDeploymentPreviewResult(
    EventDeploymentView Deployment,
    EventDeploymentRevisionView Revision);

public sealed record EventDeploymentSpecificationInput(
    int SchemaVersion,
    EventDeploymentMode EventDeploymentMode,
    InfrastructurePlacement InfrastructurePlacement,
    EventReleaseChannel ReleaseChannel,
    string EventVersion,
    Uri PublicBaseUri,
    string TenantHostname,
    string? AdminHostname,
    string TargetServerUuid,
    string? ExistingProjectUuid,
    EventResourceProfile ResourceProfile,
    EventKeycloakMode KeycloakMode,
    Uri? ExternalKeycloakEndpoint,
    string? ExternalKeycloakRealm,
    EventStorageMode StorageMode,
    Uri? ExternalStorageEndpoint,
    EventEmailMode EmailMode,
    string? SmtpHost,
    int? SmtpPort,
    EventBackupProfile BackupProfile,
    EventSecretReferencesInput? Secrets,
    LocationPrivacyErasureDurabilityMode LocationPrivacyErasureDurabilityMode =
        LocationPrivacyErasureDurabilityMode.ApplicationDatabase);

public sealed record EventSecretReferencesInput(
    string DatabaseCredentials,
    string SetupToken,
    string KeycloakClientSecret,
    string? KeycloakAdmin,
    string? KeycloakDatabase,
    string? ObjectStorage,
    string? Smtp,
    string? Redis,
    string? LocationPrivacyAuthority = null);

public sealed record CreateEventDeploymentPreviewCommand(
    Guid CustomerAccountId,
    Guid InfrastructureConnectionId,
    string DisplayName,
    EventDeploymentSpecificationInput? Specification)
    : IRequest<CommandResult<EventDeploymentPreviewResult>>, IAuthorizedRequest;

public sealed record UpdateEventDeploymentPreviewCommand(
    Guid DeploymentId,
    EventDeploymentSpecificationInput? Specification)
    : IRequest<CommandResult<EventDeploymentPreviewResult>>, IAuthorizedRequest;

public sealed record ApproveEventDeploymentRevisionCommand(
    Guid DeploymentId,
    long Revision,
    string SpecificationHash,
    string PreviewHash)
    : IRequest<CommandResult<EventDeploymentRevisionView>>, IAuthorizedRequest;

public sealed record GetEventDeploymentQuery(Guid DeploymentId)
    : IRequest<CommandResult<EventDeploymentView>>, IAuthorizedRequest;

public sealed record GetEventDeploymentRevisionQuery(Guid DeploymentId, long Revision)
    : IRequest<CommandResult<EventDeploymentRevisionView>>, IAuthorizedRequest;

public sealed record GetLatestEventDeploymentRevisionQuery(Guid DeploymentId)
    : IRequest<CommandResult<EventDeploymentRevisionView>>, IAuthorizedRequest;

internal sealed record CanonicalDeploymentPreview(
    DeploymentPreviewDocument Document,
    string SpecificationJson,
    string SpecificationHash,
    string PreviewJson,
    string PreviewHash);
