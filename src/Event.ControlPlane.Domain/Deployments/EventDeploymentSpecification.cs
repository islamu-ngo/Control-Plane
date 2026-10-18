// ABOUTME: Defines the single closed, versioned Event deployment specification supported by the Control Plane.
// ABOUTME: Accepts only typed Event choices and opaque secret references, never arbitrary provider resources or values.

using Event.ControlPlane.Domain.Common;
using System.Text.Json.Serialization;

namespace Event.ControlPlane.Domain.Deployments;

public enum EventReleaseChannel
{
    Stable,
    Preview
}

public enum EventResourceProfile
{
    Small,
    Standard,
    Large
}

public enum EventKeycloakMode
{
    External,
    Managed
}

public enum EventStorageMode
{
    LocalPersistent,
    S3Compatible
}

public enum EventEmailMode
{
    Disabled,
    ExternalSmtp
}

public enum EventBackupProfile
{
    Standard7Days,
    Extended30Days
}

public enum LocationPrivacyErasureDurabilityMode
{
    ApplicationDatabase,
    RetainedAuthority
}

public sealed record EventDomainSettings
{
    private EventDomainSettings()
    {
        PublicBaseUri = null!;
        TenantHostname = null!;
    }

    private EventDomainSettings(Uri publicBaseUri, string tenantHostname, string? adminHostname)
    {
        PublicBaseUri = SpecificationGuard.HttpsEndpoint(publicBaseUri, true, nameof(publicBaseUri));
        TenantHostname = SpecificationGuard.Hostname(tenantHostname, true, nameof(tenantHostname));
        AdminHostname = adminHostname is null
            ? null
            : SpecificationGuard.Hostname(adminHostname, false, nameof(adminHostname));
    }

    public Uri PublicBaseUri { get; }
    public string TenantHostname { get; }
    public string? AdminHostname { get; }

    public static EventDomainSettings Create(
        Uri publicBaseUri,
        string tenantHostname,
        string? adminHostname) =>
        new(publicBaseUri, tenantHostname, adminHostname);
}

public sealed record EventIdentitySettings
{
    private EventIdentitySettings()
    {
    }

    private EventIdentitySettings(
        EventKeycloakMode mode,
        Uri? externalEndpoint,
        string? externalRealm)
    {
        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode));
        }

        if (mode == EventKeycloakMode.External)
        {
            ExternalEndpoint = SpecificationGuard.HttpsEndpoint(
                externalEndpoint ?? throw new ArgumentNullException(nameof(externalEndpoint)),
                false,
                nameof(externalEndpoint));
            ExternalRealm = DomainGuard.Required(externalRealm!, 100, nameof(externalRealm));
        }
        else if (externalEndpoint is not null || externalRealm is not null)
        {
            throw new ArgumentException("Managed Keycloak settings are derived and cannot include an external endpoint or realm.");
        }

        Mode = mode;
    }

    public EventKeycloakMode Mode { get; }
    public Uri? ExternalEndpoint { get; }
    public string? ExternalRealm { get; }

    public static EventIdentitySettings Create(
        EventKeycloakMode mode,
        Uri? externalEndpoint,
        string? externalRealm) =>
        new(mode, externalEndpoint, externalRealm);
}

public sealed record EventStorageSettings
{
    private EventStorageSettings()
    {
    }

    private EventStorageSettings(EventStorageMode mode, Uri? externalEndpoint)
    {
        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode));
        }

        ExternalEndpoint = mode switch
        {
            EventStorageMode.LocalPersistent when externalEndpoint is null => null,
            EventStorageMode.S3Compatible when externalEndpoint is not null =>
                SpecificationGuard.HttpsEndpoint(externalEndpoint, false, nameof(externalEndpoint)),
            EventStorageMode.LocalPersistent => throw new ArgumentException(
                "Local persistent storage cannot include an external endpoint.",
                nameof(externalEndpoint)),
            _ => throw new ArgumentNullException(
                nameof(externalEndpoint),
                "S3-compatible storage requires an HTTPS endpoint.")
        };
        Mode = mode;
    }

    public EventStorageMode Mode { get; }
    public Uri? ExternalEndpoint { get; }

    public static EventStorageSettings Create(EventStorageMode mode, Uri? externalEndpoint) =>
        new(mode, externalEndpoint);
}

public sealed record EventEmailSettings
{
    private EventEmailSettings()
    {
    }

    private EventEmailSettings(EventEmailMode mode, string? host, int? port)
    {
        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode));
        }

        if (mode == EventEmailMode.Disabled)
        {
            if (host is not null || port is not null)
            {
                throw new ArgumentException("Disabled email cannot include SMTP settings.");
            }
        }
        else
        {
            Host = SpecificationGuard.Hostname(host!, false, nameof(host));
            if (port is null or < 1 or > 65_535)
            {
                throw new ArgumentOutOfRangeException(nameof(port));
            }

            Port = port;
        }

        Mode = mode;
    }

    public EventEmailMode Mode { get; }
    public string? Host { get; }
    public int? Port { get; }

    public static EventEmailSettings Create(EventEmailMode mode, string? host, int? port) =>
        new(mode, host, port);
}

public sealed record EventSecretReferences
{
    private EventSecretReferences()
    {
        DatabaseCredentials = null!;
        SetupToken = null!;
        KeycloakClientSecret = null!;
    }

    private EventSecretReferences(
        string databaseCredentials,
        string setupToken,
        string keycloakClientSecret,
        string? keycloakAdmin,
        string? keycloakDatabase,
        string? objectStorage,
        string? smtp,
        string? redis,
        string? locationPrivacyAuthority)
    {
        DatabaseCredentials = SpecificationGuard.SecretReference(
            databaseCredentials,
            nameof(databaseCredentials));
        SetupToken = SpecificationGuard.SecretReference(setupToken, nameof(setupToken));
        KeycloakClientSecret = SpecificationGuard.SecretReference(
            keycloakClientSecret,
            nameof(keycloakClientSecret));
        KeycloakAdmin = SpecificationGuard.OptionalSecretReference(keycloakAdmin, nameof(keycloakAdmin));
        KeycloakDatabase = SpecificationGuard.OptionalSecretReference(
            keycloakDatabase,
            nameof(keycloakDatabase));
        ObjectStorage = SpecificationGuard.OptionalSecretReference(objectStorage, nameof(objectStorage));
        Smtp = SpecificationGuard.OptionalSecretReference(smtp, nameof(smtp));
        Redis = SpecificationGuard.OptionalSecretReference(redis, nameof(redis));
        LocationPrivacyAuthority = SpecificationGuard.OptionalSecretReference(
            locationPrivacyAuthority,
            nameof(locationPrivacyAuthority));
    }

    public string DatabaseCredentials { get; }
    public string SetupToken { get; }
    public string KeycloakClientSecret { get; }
    public string? KeycloakAdmin { get; }
    public string? KeycloakDatabase { get; }
    public string? ObjectStorage { get; }
    public string? Smtp { get; }
    public string? Redis { get; }
    [JsonIgnore]
    public string? LocationPrivacyAuthority { get; }

    public static EventSecretReferences Create(
        string databaseCredentials,
        string setupToken,
        string keycloakClientSecret,
        string? keycloakAdmin,
        string? keycloakDatabase,
        string? objectStorage,
        string? smtp,
        string? redis,
        string? locationPrivacyAuthority = null) =>
        new(
            databaseCredentials,
            setupToken,
            keycloakClientSecret,
            keycloakAdmin,
            keycloakDatabase,
            objectStorage,
            smtp,
            redis,
            locationPrivacyAuthority);
}

public sealed record EventDeploymentSpecification
{
    public const int CurrentSchemaVersion = 3;

    private EventDeploymentSpecification()
    {
        EventVersion = null!;
        Domains = null!;
        TargetServerUuid = null!;
        Identity = null!;
        Storage = null!;
        Email = null!;
        Secrets = null!;
        LocationPrivacyErasureDurabilityMode =
            LocationPrivacyErasureDurabilityMode.ApplicationDatabase;
    }

    private EventDeploymentSpecification(
        int schemaVersion,
        EventDeploymentMode eventDeploymentMode,
        InfrastructurePlacement infrastructurePlacement,
        EventReleaseChannel releaseChannel,
        string eventVersion,
        EventDomainSettings domains,
        string targetServerUuid,
        string? existingProjectUuid,
        EventResourceProfile resourceProfile,
        EventIdentitySettings identity,
        EventStorageSettings storage,
        EventEmailSettings email,
        EventBackupProfile backupProfile,
        EventSecretReferences secrets,
        LocationPrivacyErasureDurabilityMode locationPrivacyErasureDurabilityMode)
    {
        if (schemaVersion is < 2 or > CurrentSchemaVersion)
        {
            throw new ArgumentOutOfRangeException(nameof(schemaVersion));
        }

        if (!Enum.IsDefined(eventDeploymentMode)
            || !Enum.IsDefined(infrastructurePlacement)
            || !Enum.IsDefined(releaseChannel)
            || !Enum.IsDefined(resourceProfile)
            || !Enum.IsDefined(backupProfile)
            || !Enum.IsDefined(locationPrivacyErasureDurabilityMode))
        {
            throw new ArgumentOutOfRangeException(
                nameof(eventDeploymentMode),
                "Every specification choice must be defined.");
        }

        SchemaVersion = schemaVersion;
        EventDeploymentMode = eventDeploymentMode;
        InfrastructurePlacement = infrastructurePlacement;
        ReleaseChannel = releaseChannel;
        EventVersion = SpecificationGuard.EventVersion(eventVersion);
        Domains = domains ?? throw new ArgumentNullException(nameof(domains));
        TargetServerUuid = SpecificationGuard.ProviderReference(targetServerUuid, nameof(targetServerUuid));
        ExistingProjectUuid = existingProjectUuid is null
            ? null
            : SpecificationGuard.ProviderReference(existingProjectUuid, nameof(existingProjectUuid));
        ResourceProfile = resourceProfile;
        Identity = identity ?? throw new ArgumentNullException(nameof(identity));
        Storage = storage ?? throw new ArgumentNullException(nameof(storage));
        Email = email ?? throw new ArgumentNullException(nameof(email));
        BackupProfile = backupProfile;
        Secrets = secrets ?? throw new ArgumentNullException(nameof(secrets));
        LocationPrivacyErasureDurabilityMode = locationPrivacyErasureDurabilityMode;

        if (schemaVersion == 2
            && (locationPrivacyErasureDurabilityMode
                    != LocationPrivacyErasureDurabilityMode.ApplicationDatabase
                || Secrets.LocationPrivacyAuthority is not null))
        {
            throw new ArgumentException(
                "Schema version 2 supports only application-database erasure durability.",
                nameof(schemaVersion));
        }

        ValidateInfrastructurePlacement();
        EventDeploymentSettingsCompatibility.ValidateSecrets(
            Identity.Mode,
            Storage.Mode,
            Email.Mode,
            LocationPrivacyErasureDurabilityMode,
            Secrets);
    }

    public int SchemaVersion { get; }
    public EventDeploymentMode EventDeploymentMode { get; }
    public InfrastructurePlacement InfrastructurePlacement { get; }
    public EventReleaseChannel ReleaseChannel { get; }
    public string EventVersion { get; }
    public EventDomainSettings Domains { get; }
    public string TargetServerUuid { get; }
    public string? ExistingProjectUuid { get; }
    public EventResourceProfile ResourceProfile { get; }
    public EventIdentitySettings Identity { get; }
    public EventStorageSettings Storage { get; }
    public EventEmailSettings Email { get; }
    public EventBackupProfile BackupProfile { get; }
    public EventSecretReferences Secrets { get; }
    public LocationPrivacyErasureDurabilityMode LocationPrivacyErasureDurabilityMode { get; }

    public static EventDeploymentSpecification Create(
        EventDeploymentMode eventDeploymentMode,
        InfrastructurePlacement infrastructurePlacement,
        EventReleaseChannel releaseChannel,
        string eventVersion,
        EventDomainSettings domains,
        string targetServerUuid,
        string? existingProjectUuid,
        EventResourceProfile resourceProfile,
        EventIdentitySettings identity,
        EventStorageSettings storage,
        EventEmailSettings email,
        EventBackupProfile backupProfile,
        EventSecretReferences secrets,
        LocationPrivacyErasureDurabilityMode locationPrivacyErasureDurabilityMode =
            LocationPrivacyErasureDurabilityMode.ApplicationDatabase) =>
        new(
            CurrentSchemaVersion,
            eventDeploymentMode,
            infrastructurePlacement,
            releaseChannel,
            eventVersion,
            domains,
            targetServerUuid,
            existingProjectUuid,
            resourceProfile,
            identity,
            storage,
            email,
            backupProfile,
            secrets,
            locationPrivacyErasureDurabilityMode);

    public static EventDeploymentSpecification RestorePersisted(
        int schemaVersion,
        EventDeploymentMode eventDeploymentMode,
        InfrastructurePlacement infrastructurePlacement,
        EventReleaseChannel releaseChannel,
        string eventVersion,
        EventDomainSettings domains,
        string targetServerUuid,
        string? existingProjectUuid,
        EventResourceProfile resourceProfile,
        EventIdentitySettings identity,
        EventStorageSettings storage,
        EventEmailSettings email,
        EventBackupProfile backupProfile,
        EventSecretReferences secrets,
        LocationPrivacyErasureDurabilityMode locationPrivacyErasureDurabilityMode =
            LocationPrivacyErasureDurabilityMode.ApplicationDatabase) =>
        new(
            schemaVersion,
            eventDeploymentMode,
            infrastructurePlacement,
            releaseChannel,
            eventVersion,
            domains,
            targetServerUuid,
            existingProjectUuid,
            resourceProfile,
            identity,
            storage,
            email,
            backupProfile,
            secrets,
            locationPrivacyErasureDurabilityMode);

    private void ValidateInfrastructurePlacement()
    {
        if (InfrastructurePlacement == InfrastructurePlacement.ExistingManagedResources
            && ExistingProjectUuid is null)
        {
            throw new ArgumentException(
                "Existing managed resources require an existing Coolify project reference.",
                nameof(ExistingProjectUuid));
        }

        if (InfrastructurePlacement != InfrastructurePlacement.ExistingManagedResources
            && ExistingProjectUuid is not null)
        {
            throw new ArgumentException(
                "Isolated-project and dedicated-server placements derive their project identity.",
                nameof(ExistingProjectUuid));
        }
    }

}

internal static class EventDeploymentSettingsCompatibility
{
    public static void ValidateSecrets(
        EventKeycloakMode keycloakMode,
        EventStorageMode storageMode,
        EventEmailMode emailMode,
        LocationPrivacyErasureDurabilityMode locationPrivacyErasureDurabilityMode,
        EventSecretReferences secrets)
    {
        RequireConditionalPair(
            keycloakMode == EventKeycloakMode.Managed,
            secrets.KeycloakAdmin,
            secrets.KeycloakDatabase,
            "Managed Keycloak requires admin and database secret references.");
        RequireConditional(
            storageMode == EventStorageMode.S3Compatible,
            secrets.ObjectStorage,
            "S3-compatible storage requires an object-storage secret reference.");
        RequireConditional(
            emailMode == EventEmailMode.ExternalSmtp,
            secrets.Smtp,
            "External SMTP requires an SMTP secret reference.");
        RequireConditional(
            locationPrivacyErasureDurabilityMode
                == LocationPrivacyErasureDurabilityMode.RetainedAuthority,
            secrets.LocationPrivacyAuthority,
            "Retained-authority erasure durability requires exactly one authority secret reference.");
    }

    private static void RequireConditional(bool required, string? value, string message)
    {
        if (required != (value is not null))
        {
            throw new ArgumentException(message);
        }
    }

    private static void RequireConditionalPair(
        bool required,
        string? first,
        string? second,
        string message)
    {
        if (required != (first is not null) || required != (second is not null))
        {
            throw new ArgumentException(message);
        }
    }
}

internal static class SpecificationGuard
{
    public static string EventVersion(string value)
    {
        var normalized = DomainGuard.Required(value, 100, nameof(value));
        if (!normalized.Any(char.IsAsciiDigit)
            || normalized.Any(character =>
                !(char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '+')))
        {
            throw new ArgumentException(
                "Event versions must be release identifiers, not image references.",
                nameof(value));
        }

        return normalized;
    }

    public static string ProviderReference(string value, string parameterName)
    {
        var normalized = DomainGuard.Required(value, 200, parameterName);
        if (normalized.Any(character =>
                !(char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.')))
        {
            throw new ArgumentException("Provider references contain unsupported characters.", parameterName);
        }

        return normalized;
    }

    public static string ContractReference(string value, string parameterName)
    {
        var normalized = DomainGuard.Required(value, 100, parameterName);
        if (normalized.Any(character =>
                !(char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.')))
        {
            throw new ArgumentException("Contract references contain unsupported characters.", parameterName);
        }

        return normalized;
    }

    public static string Hostname(string value, bool allowWildcard, string parameterName)
    {
        var normalized = DomainGuard.Required(value, 253, parameterName)
            .TrimEnd('.')
            .ToLowerInvariant();
        var host = allowWildcard && normalized.StartsWith("*.", StringComparison.Ordinal)
            ? normalized[2..]
            : normalized;
        if (normalized.Contains('*') && !normalized.StartsWith("*.", StringComparison.Ordinal)
            || !allowWildcard && normalized.Contains('*')
            || Uri.CheckHostName(host) == UriHostNameType.Unknown)
        {
            throw new ArgumentException("A valid hostname is required.", parameterName);
        }

        return normalized;
    }

    public static Uri HttpsEndpoint(Uri value, bool originOnly, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(value, parameterName);
        if (!value.IsAbsoluteUri
            || !string.Equals(value.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrEmpty(value.UserInfo)
            || !string.IsNullOrEmpty(value.Query)
            || !string.IsNullOrEmpty(value.Fragment)
            || originOnly && value.AbsolutePath != "/")
        {
            throw new ArgumentException("A clean HTTPS endpoint is required.", parameterName);
        }

        return value;
    }

    public static string SecretReference(string value, string parameterName) =>
        OptionalSecretReference(value, parameterName)
        ?? throw new ArgumentNullException(parameterName);

    public static string? OptionalSecretReference(string? value, string parameterName)
    {
        if (value is null)
        {
            return null;
        }

        var normalized = DomainGuard.Required(value, 500, parameterName);
        if (!Uri.TryCreate(normalized, UriKind.Absolute, out var reference)
            || !string.Equals(reference.Scheme, "secret", StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(reference.Host)
            || string.IsNullOrWhiteSpace(reference.AbsolutePath.Trim('/'))
            || !string.IsNullOrEmpty(reference.UserInfo)
            || !string.IsNullOrEmpty(reference.Query)
            || !string.IsNullOrEmpty(reference.Fragment))
        {
            throw new ArgumentException(
                "Secret inputs must be opaque secret:// references.",
                parameterName);
        }

        return normalized;
    }
}
