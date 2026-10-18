// ABOUTME: Writes deployment specifications and previews in one fixed canonical JSON order before hashing.
// ABOUTME: Excludes ambient state and uses lowercase SHA-256 so revision identity is byte-stable across processes.

using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Event.ControlPlane.Domain.Deployments;

namespace Event.ControlPlane.Application.Features.Deployments;

public sealed class DeploymentSpecificationCanonicalizer
{
    private static readonly JsonSerializerOptions ReadOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    public (string Json, string Hash) CanonicalizeSpecification(
        EventDeploymentSpecification specification)
    {
        ArgumentNullException.ThrowIfNull(specification);
        return Write(writer => WriteSpecification(writer, specification));
    }

    public (string Json, string Hash) CanonicalizePreview(DeploymentPreviewDocument preview)
    {
        ArgumentNullException.ThrowIfNull(preview);
        return Write(writer => WritePreview(writer, preview));
    }

    public DeploymentPreviewDocument ReadPreview(string canonicalJson) =>
        JsonSerializer.Deserialize<DeploymentPreviewDocument>(canonicalJson, ReadOptions)
        ?? throw new InvalidOperationException("The stored deployment preview is invalid.");

    public EventDeploymentSpecification ReadSpecification(string canonicalJson)
    {
        var persisted = JsonSerializer.Deserialize<PersistedDeploymentSpecification>(
                canonicalJson,
                ReadOptions)
            ?? throw new InvalidOperationException("The stored deployment specification is invalid.");
        var mode = persisted.SchemaVersion switch
        {
            2 when persisted.LocationPrivacyErasureDurabilityMode is null
                && persisted.Secrets.LocationPrivacyAuthority is null =>
                LocationPrivacyErasureDurabilityMode.ApplicationDatabase,
            3 when persisted.LocationPrivacyErasureDurabilityMode is { } configured => configured,
            _ => throw new InvalidOperationException(
                "The stored deployment specification schema is invalid or unsupported.")
        };

        return EventDeploymentSpecification.RestorePersisted(
            persisted.SchemaVersion,
            persisted.EventDeploymentMode,
            persisted.InfrastructurePlacement,
            persisted.ReleaseChannel,
            persisted.EventVersion,
            EventDomainSettings.Create(
                persisted.Domains.PublicBaseUri,
                persisted.Domains.TenantHostname,
                persisted.Domains.AdminHostname),
            persisted.TargetServerUuid,
            persisted.ExistingProjectUuid,
            persisted.ResourceProfile,
            EventIdentitySettings.Create(
                persisted.Identity.Mode,
                persisted.Identity.ExternalEndpoint,
                persisted.Identity.ExternalRealm),
            EventStorageSettings.Create(
                persisted.Storage.Mode,
                persisted.Storage.ExternalEndpoint),
            EventEmailSettings.Create(
                persisted.Email.Mode,
                persisted.Email.Host,
                persisted.Email.Port),
            persisted.BackupProfile,
            EventSecretReferences.Create(
                persisted.Secrets.DatabaseCredentials,
                persisted.Secrets.SetupToken,
                persisted.Secrets.KeycloakClientSecret,
                persisted.Secrets.KeycloakAdmin,
                persisted.Secrets.KeycloakDatabase,
                persisted.Secrets.ObjectStorage,
                persisted.Secrets.Smtp,
                persisted.Secrets.Redis,
                persisted.Secrets.LocationPrivacyAuthority),
            mode);
    }

    private static (string Json, string Hash) Write(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            write(writer);
        }

        var bytes = buffer.WrittenSpan;
        return (
            Encoding.UTF8.GetString(bytes),
            Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
    }

    private static void WriteSpecification(
        Utf8JsonWriter writer,
        EventDeploymentSpecification specification)
    {
        writer.WriteStartObject();
        writer.WriteNumber("schemaVersion", specification.SchemaVersion);
        writer.WriteString("eventDeploymentMode", specification.EventDeploymentMode.ToString());
        writer.WriteString("infrastructurePlacement", specification.InfrastructurePlacement.ToString());
        writer.WriteString("releaseChannel", specification.ReleaseChannel.ToString());
        writer.WriteString("eventVersion", specification.EventVersion);
        writer.WritePropertyName("domains");
        writer.WriteStartObject();
        writer.WriteString("publicBaseUri", specification.Domains.PublicBaseUri.AbsoluteUri);
        writer.WriteString("tenantHostname", specification.Domains.TenantHostname);
        WriteOptional(writer, "adminHostname", specification.Domains.AdminHostname);
        writer.WriteEndObject();
        writer.WriteString("targetServerUuid", specification.TargetServerUuid);
        WriteOptional(writer, "existingProjectUuid", specification.ExistingProjectUuid);
        writer.WriteString("resourceProfile", specification.ResourceProfile.ToString());
        writer.WritePropertyName("identity");
        writer.WriteStartObject();
        writer.WriteString("mode", specification.Identity.Mode.ToString());
        WriteOptional(writer, "externalEndpoint", specification.Identity.ExternalEndpoint?.AbsoluteUri);
        WriteOptional(writer, "externalRealm", specification.Identity.ExternalRealm);
        writer.WriteEndObject();
        writer.WritePropertyName("storage");
        writer.WriteStartObject();
        writer.WriteString("mode", specification.Storage.Mode.ToString());
        WriteOptional(writer, "externalEndpoint", specification.Storage.ExternalEndpoint?.AbsoluteUri);
        writer.WriteEndObject();
        writer.WritePropertyName("email");
        writer.WriteStartObject();
        writer.WriteString("mode", specification.Email.Mode.ToString());
        WriteOptional(writer, "host", specification.Email.Host);
        if (specification.Email.Port is { } port)
        {
            writer.WriteNumber("port", port);
        }
        else
        {
            writer.WriteNull("port");
        }

        writer.WriteEndObject();
        writer.WriteString("backupProfile", specification.BackupProfile.ToString());
        if (specification.SchemaVersion >= 3)
        {
            writer.WriteString(
                "locationPrivacyErasureDurabilityMode",
                specification.LocationPrivacyErasureDurabilityMode.ToString());
        }

        writer.WritePropertyName("secrets");
        writer.WriteStartObject();
        writer.WriteString("databaseCredentials", specification.Secrets.DatabaseCredentials);
        writer.WriteString("setupToken", specification.Secrets.SetupToken);
        writer.WriteString("keycloakClientSecret", specification.Secrets.KeycloakClientSecret);
        WriteOptional(writer, "keycloakAdmin", specification.Secrets.KeycloakAdmin);
        WriteOptional(writer, "keycloakDatabase", specification.Secrets.KeycloakDatabase);
        WriteOptional(writer, "objectStorage", specification.Secrets.ObjectStorage);
        WriteOptional(writer, "smtp", specification.Secrets.Smtp);
        WriteOptional(writer, "redis", specification.Secrets.Redis);
        if (specification.SchemaVersion >= 3)
        {
            WriteOptional(
                writer,
                "locationPrivacyAuthority",
                specification.Secrets.LocationPrivacyAuthority);
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static void WritePreview(Utf8JsonWriter writer, DeploymentPreviewDocument preview)
    {
        writer.WriteStartObject();
        writer.WriteString("specificationHash", preview.SpecificationHash);
        writer.WriteString("eventDeploymentMode", preview.EventDeploymentMode.ToString());
        writer.WriteString("infrastructurePlacement", preview.InfrastructurePlacement.ToString());
        writer.WriteString("overallRisk", preview.OverallRisk.ToString());
        writer.WritePropertyName("resourceAllocation");
        writer.WriteStartObject();
        writer.WriteString("profile", preview.ResourceAllocation.Profile.ToString());
        writer.WriteNumber("apiCpuMillicores", preview.ResourceAllocation.ApiCpuMillicores);
        writer.WriteNumber("apiMemoryMiB", preview.ResourceAllocation.ApiMemoryMiB);
        writer.WriteNumber("uiCpuMillicores", preview.ResourceAllocation.UiCpuMillicores);
        writer.WriteNumber("uiMemoryMiB", preview.ResourceAllocation.UiMemoryMiB);
        writer.WriteNumber("databaseCpuMillicores", preview.ResourceAllocation.DatabaseCpuMillicores);
        writer.WriteNumber("databaseMemoryMiB", preview.ResourceAllocation.DatabaseMemoryMiB);
        writer.WriteNumber("databaseStorageGiB", preview.ResourceAllocation.DatabaseStorageGiB);
        writer.WriteNumber("redisMemoryMiB", preview.ResourceAllocation.RedisMemoryMiB);
        writer.WriteNumber("backupRetentionDays", preview.ResourceAllocation.BackupRetentionDays);
        writer.WriteEndObject();
        writer.WritePropertyName("compatibility");
        writer.WriteStartArray();
        foreach (var item in preview.Compatibility
                     .OrderBy(value => value.Component, StringComparer.Ordinal)
                     .ThenBy(value => value.Code, StringComparer.Ordinal))
        {
            writer.WriteStartObject();
            writer.WriteString("component", item.Component);
            writer.WriteString("state", item.State.ToString());
            writer.WriteString("code", item.Code);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        WriteStrings(writer, "warnings", preview.Warnings);
        writer.WritePropertyName("steps");
        writer.WriteStartArray();
        foreach (var step in preview.Steps
                     .OrderBy(value => value.ResourceKind, StringComparer.Ordinal)
                     .ThenBy(value => value.ResourceKey, StringComparer.Ordinal)
                     .ThenBy(value => value.Action)
                     .ThenBy(value => value.ReasonCode, StringComparer.Ordinal))
        {
            writer.WriteStartObject();
            writer.WriteString("resourceKind", step.ResourceKind);
            writer.WriteString("resourceKey", step.ResourceKey);
            writer.WriteString("action", step.Action.ToString());
            writer.WriteString("risk", step.Risk.ToString());
            writer.WriteString("reasonCode", step.ReasonCode);
            WriteOptional(writer, "desiredVersion", step.DesiredVersion);
            WriteStrings(writer, "secretReferencePurposes", step.SecretReferencePurposes);
            writer.WriteString("rollbackCode", step.RollbackCode);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        WriteStrings(writer, "rollbackNotes", preview.RollbackNotes);
        writer.WriteEndObject();
    }

    private static void WriteStrings(
        Utf8JsonWriter writer,
        string propertyName,
        IEnumerable<string> values)
    {
        writer.WritePropertyName(propertyName);
        writer.WriteStartArray();
        foreach (var value in values.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            writer.WriteStringValue(value);
        }

        writer.WriteEndArray();
    }

    private static void WriteOptional(
        Utf8JsonWriter writer,
        string propertyName,
        string? value)
    {
        if (value is null)
        {
            writer.WriteNull(propertyName);
        }
        else
        {
            writer.WriteString(propertyName, value);
        }
    }

    private sealed record PersistedDeploymentSpecification(
        int SchemaVersion,
        EventDeploymentMode EventDeploymentMode,
        InfrastructurePlacement InfrastructurePlacement,
        EventReleaseChannel ReleaseChannel,
        string EventVersion,
        PersistedDomainSettings Domains,
        string TargetServerUuid,
        string? ExistingProjectUuid,
        EventResourceProfile ResourceProfile,
        PersistedIdentitySettings Identity,
        PersistedStorageSettings Storage,
        PersistedEmailSettings Email,
        EventBackupProfile BackupProfile,
        LocationPrivacyErasureDurabilityMode? LocationPrivacyErasureDurabilityMode,
        PersistedSecretReferences Secrets);

    private sealed record PersistedDomainSettings(
        Uri PublicBaseUri,
        string TenantHostname,
        string? AdminHostname);

    private sealed record PersistedIdentitySettings(
        EventKeycloakMode Mode,
        Uri? ExternalEndpoint,
        string? ExternalRealm);

    private sealed record PersistedStorageSettings(
        EventStorageMode Mode,
        Uri? ExternalEndpoint);

    private sealed record PersistedEmailSettings(
        EventEmailMode Mode,
        string? Host,
        int? Port);

    private sealed record PersistedSecretReferences(
        string DatabaseCredentials,
        string SetupToken,
        string KeycloakClientSecret,
        string? KeycloakAdmin,
        string? KeycloakDatabase,
        string? ObjectStorage,
        string? Smtp,
        string? Redis,
        string? LocationPrivacyAuthority);
}
