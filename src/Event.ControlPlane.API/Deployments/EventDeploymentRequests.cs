// ABOUTME: Defines strict deployment preview, approval, and provisioning HTTP request contracts.
// ABOUTME: Converts transport-only specification values into provider-independent Application inputs.

using System.Text.Json.Serialization;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Domain.Deployments;

namespace Event.ControlPlane.API.Deployments;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreateEventDeploymentPreviewRequest
{
    public required Guid CustomerAccountId { get; init; }
    public required Guid InfrastructureConnectionId { get; init; }
    public required string DisplayName { get; init; }
    public required EventDeploymentSpecificationRequest? Specification { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateEventDeploymentPreviewRequest
{
    public required EventDeploymentSpecificationRequest? Specification { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ApproveEventDeploymentRevisionRequest
{
    public required string SpecificationHash { get; init; }
    public required string PreviewHash { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ProvisionEventDeploymentRequest
{
    public required string SpecificationHash { get; init; }
    public required string PreviewHash { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class EventDeploymentSpecificationRequest
{
    public required int SchemaVersion { get; init; }
    public required EventDeploymentMode EventDeploymentMode { get; init; }
    public required InfrastructurePlacement InfrastructurePlacement { get; init; }
    public required EventReleaseChannel ReleaseChannel { get; init; }
    public required string EventVersion { get; init; }
    public required Uri PublicBaseUri { get; init; }
    public required string TenantHostname { get; init; }
    public string? AdminHostname { get; init; }
    public required string TargetServerUuid { get; init; }
    public string? ExistingProjectUuid { get; init; }
    public required EventResourceProfile ResourceProfile { get; init; }
    public required EventKeycloakMode KeycloakMode { get; init; }
    public Uri? ExternalKeycloakEndpoint { get; init; }
    public string? ExternalKeycloakRealm { get; init; }
    public required EventStorageMode StorageMode { get; init; }
    public Uri? ExternalStorageEndpoint { get; init; }
    public required EventEmailMode EmailMode { get; init; }
    public string? SmtpHost { get; init; }
    public int? SmtpPort { get; init; }
    public required EventBackupProfile BackupProfile { get; init; }
    public required EventSecretReferencesRequest? Secrets { get; init; }
    public LocationPrivacyErasureDurabilityMode LocationPrivacyErasureDurabilityMode { get; init; } =
        LocationPrivacyErasureDurabilityMode.ApplicationDatabase;

    public EventDeploymentSpecificationInput ToInput() =>
        new(
            SchemaVersion,
            EventDeploymentMode,
            InfrastructurePlacement,
            ReleaseChannel,
            EventVersion,
            PublicBaseUri,
            TenantHostname,
            AdminHostname,
            TargetServerUuid,
            ExistingProjectUuid,
            ResourceProfile,
            KeycloakMode,
            ExternalKeycloakEndpoint,
            ExternalKeycloakRealm,
            StorageMode,
            ExternalStorageEndpoint,
            EmailMode,
            SmtpHost,
            SmtpPort,
            BackupProfile,
            Secrets?.ToInput(),
            LocationPrivacyErasureDurabilityMode);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class EventSecretReferencesRequest
{
    public required string DatabaseCredentials { get; init; }
    public required string SetupToken { get; init; }
    public required string KeycloakClientSecret { get; init; }
    public string? KeycloakAdmin { get; init; }
    public string? KeycloakDatabase { get; init; }
    public string? ObjectStorage { get; init; }
    public string? Smtp { get; init; }
    public string? Redis { get; init; }
    public string? LocationPrivacyAuthority { get; init; }

    public EventSecretReferencesInput ToInput() =>
        new(
            DatabaseCredentials,
            SetupToken,
            KeycloakClientSecret,
            KeycloakAdmin,
            KeycloakDatabase,
            ObjectStorage,
            Smtp,
            Redis,
            LocationPrivacyAuthority);
}
