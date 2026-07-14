// ABOUTME: Defines the closed customer policy values permitted in immutable provisioning profile revisions.
// ABOUTME: Bounds Event references, quotas, branding, domains, and typed initial settings without raw infrastructure input.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Event.ControlPlane.Domain.Common;
using Event.ControlPlane.Domain.Deployments;

namespace Event.ControlPlane.Domain.Onboarding;

public enum EventAuthorizationMode
{
    Local,
    ExternalCerbos
}

public enum CustomerProvisioningStorageMode
{
    LocalPersistent,
    ManagedMinio,
    ExternalS3Compatible,
    S3Compatible
}

public enum EventTenantSettingValueKind
{
    String,
    Boolean,
    Integer
}

public sealed record CustomerProvisioningSecretReferences
{
    private CustomerProvisioningSecretReferences()
    {
        DatabaseCredentials = null!;
        SetupToken = null!;
        KeycloakClientSecret = null!;
    }

    private CustomerProvisioningSecretReferences(
        string databaseCredentials,
        string setupToken,
        string keycloakClientSecret,
        string? keycloakAdmin,
        string? keycloakDatabase,
        string? objectStorage,
        string? smtp,
        string? redis,
        string? authorization)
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
        Authorization = SpecificationGuard.OptionalSecretReference(authorization, nameof(authorization));
    }

    public string DatabaseCredentials { get; }
    public string SetupToken { get; }
    public string KeycloakClientSecret { get; }
    public string? KeycloakAdmin { get; }
    public string? KeycloakDatabase { get; }
    public string? ObjectStorage { get; }
    public string? Smtp { get; }
    public string? Redis { get; }
    public string? Authorization { get; }

    public static CustomerProvisioningSecretReferences Create(
        string databaseCredentials,
        string setupToken,
        string keycloakClientSecret,
        string? keycloakAdmin,
        string? keycloakDatabase,
        string? objectStorage,
        string? smtp,
        string? redis,
        string? authorization) =>
        new(
            databaseCredentials,
            setupToken,
            keycloakClientSecret,
            keycloakAdmin,
            keycloakDatabase,
            objectStorage,
            smtp,
            redis,
            authorization);
}

public sealed record EventModulePolicy
{
    private EventModulePolicy()
    {
        Key = null!;
    }

    private EventModulePolicy(string key)
    {
        Key = SpecificationGuard.ContractReference(key, nameof(key));
    }

    public string Key { get; }

    public static EventModulePolicy Create(string key) => new(key);
}

public sealed record EventTenantQuotaPolicy
{
    private EventTenantQuotaPolicy()
    {
        Key = null!;
    }

    private EventTenantQuotaPolicy(string key, long defaultLimit, long maximumLimit)
    {
        Key = SpecificationGuard.ContractReference(key, nameof(key));
        if (defaultLimit < 0 || maximumLimit < defaultLimit)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maximumLimit),
                "Quota defaults must be non-negative and cannot exceed their provider ceiling.");
        }

        DefaultLimit = defaultLimit;
        MaximumLimit = maximumLimit;
    }

    public string Key { get; }
    public long DefaultLimit { get; }
    public long MaximumLimit { get; }

    public static EventTenantQuotaPolicy Create(string key, long defaultLimit, long maximumLimit) =>
        new(key, defaultLimit, maximumLimit);
}

public sealed record EventTenantInitialSetting
{
    private EventTenantInitialSetting()
    {
        Key = null!;
        Value = null!;
    }

    private EventTenantInitialSetting(
        string key,
        EventTenantSettingValueKind valueKind,
        string value)
    {
        Key = SpecificationGuard.ContractReference(key, nameof(key));
        if (!Enum.IsDefined(valueKind))
        {
            throw new ArgumentOutOfRangeException(nameof(valueKind));
        }

        ValueKind = valueKind;
        Value = NormalizeValue(valueKind, value);
    }

    public string Key { get; }
    public EventTenantSettingValueKind ValueKind { get; }
    public string Value { get; }

    public static EventTenantInitialSetting Create(
        string key,
        EventTenantSettingValueKind valueKind,
        string value) =>
        new(key, valueKind, value);

    private static string NormalizeValue(EventTenantSettingValueKind valueKind, string value)
    {
        if (valueKind == EventTenantSettingValueKind.String)
        {
            var normalized = DomainGuard.Required(value, 500, nameof(value));
            if (normalized.Any(char.IsControl))
            {
                throw new ArgumentException("Setting strings cannot contain control characters.", nameof(value));
            }

            return normalized;
        }

        if (valueKind == EventTenantSettingValueKind.Boolean
            && bool.TryParse(value, out var booleanValue))
        {
            return booleanValue ? "true" : "false";
        }

        if (valueKind == EventTenantSettingValueKind.Integer
            && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integerValue))
        {
            return integerValue.ToString(CultureInfo.InvariantCulture);
        }

        throw new ArgumentException("The initial setting value does not match its declared type.", nameof(value));
    }
}

public sealed record EventTenantProvisioningDefaults
{
    private readonly List<EventTenantQuotaPolicy> _quotaPolicies = [];
    private readonly List<EventTenantInitialSetting> _initialSettings = [];

    private EventTenantProvisioningDefaults()
    {
        PlanKey = null!;
    }

    private EventTenantProvisioningDefaults(
        string planKey,
        Guid planVersionId,
        IEnumerable<EventTenantQuotaPolicy> quotaPolicies,
        string? subdomain,
        string? customDomain,
        string? brandingDisplayName,
        Uri? brandingLogoUrl,
        Uri? brandingFaviconUrl,
        Uri? brandingCustomCssUrl,
        IEnumerable<EventTenantInitialSetting> initialSettings)
    {
        PlanKey = SpecificationGuard.ContractReference(planKey, nameof(planKey));
        PlanVersionId = DomainIdentity.RequireVersion7(planVersionId, nameof(planVersionId));
        Subdomain = subdomain is null
            ? null
            : SpecificationGuard.ContractReference(subdomain, nameof(subdomain));
        CustomDomain = customDomain is null
            ? null
            : SpecificationGuard.Hostname(customDomain, false, nameof(customDomain));
        BrandingDisplayName = DomainGuard.Optional(
            brandingDisplayName,
            200,
            nameof(brandingDisplayName));
        BrandingLogoUrl = OptionalHttpsAsset(brandingLogoUrl, nameof(brandingLogoUrl));
        BrandingFaviconUrl = OptionalHttpsAsset(brandingFaviconUrl, nameof(brandingFaviconUrl));
        BrandingCustomCssUrl = OptionalHttpsAsset(brandingCustomCssUrl, nameof(brandingCustomCssUrl));

        _quotaPolicies.AddRange(NormalizeUnique(
            quotaPolicies,
            policy => policy.Key,
            50,
            nameof(quotaPolicies)));
        _initialSettings.AddRange(NormalizeUnique(
            initialSettings,
            setting => setting.Key,
            32,
            nameof(initialSettings)));
    }

    public string PlanKey { get; }
    public Guid PlanVersionId { get; }
    public string? Subdomain { get; }
    public string? CustomDomain { get; }
    public string? BrandingDisplayName { get; }
    public Uri? BrandingLogoUrl { get; }
    public Uri? BrandingFaviconUrl { get; }
    public Uri? BrandingCustomCssUrl { get; }
    public IReadOnlyList<EventTenantQuotaPolicy> QuotaPolicies => _quotaPolicies.AsReadOnly();
    public IReadOnlyList<EventTenantInitialSetting> InitialSettings => _initialSettings.AsReadOnly();

    public static EventTenantProvisioningDefaults Create(
        string planKey,
        Guid planVersionId,
        IEnumerable<EventTenantQuotaPolicy> quotaPolicies,
        string? subdomain,
        string? customDomain,
        string? brandingDisplayName,
        Uri? brandingLogoUrl,
        Uri? brandingFaviconUrl,
        Uri? brandingCustomCssUrl,
        IEnumerable<EventTenantInitialSetting> initialSettings) =>
        new(
            planKey,
            planVersionId,
            quotaPolicies,
            subdomain,
            customDomain,
            brandingDisplayName,
            brandingLogoUrl,
            brandingFaviconUrl,
            brandingCustomCssUrl,
            initialSettings);

    private static Uri? OptionalHttpsAsset(Uri? value, string parameterName)
    {
        if (value is null)
        {
            return null;
        }

        var validated = SpecificationGuard.HttpsEndpoint(value, false, parameterName);
        return validated.AbsoluteUri.Length <= 2_048
            ? validated
            : throw new ArgumentException("Asset URLs cannot exceed 2048 characters.", parameterName);
    }

    private static IReadOnlyList<T> NormalizeUnique<T>(
        IEnumerable<T> values,
        Func<T, string> selectKey,
        int maximumCount,
        string parameterName)
    {
        ArgumentNullException.ThrowIfNull(values, parameterName);
        var copy = values.ToArray();
        if (copy.Length > maximumCount
            || copy.Any(value => value is null)
            || copy.Select(selectKey).Distinct(StringComparer.Ordinal).Count() != copy.Length)
        {
            throw new ArgumentException(
                $"The collection must contain no more than {maximumCount} unique values.",
                parameterName);
        }

        return copy.OrderBy(selectKey, StringComparer.Ordinal).ToArray();
    }
}

public static class CustomerProvisioningProfileCanonicalizer
{
    public static (string Json, string Hash) Canonicalize(CustomerProvisioningProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            WriteProfile(writer, profile);
        }

        var bytes = stream.ToArray();
        return (
            Encoding.UTF8.GetString(bytes),
            Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
    }

    private static void WriteProfile(Utf8JsonWriter writer, CustomerProvisioningProfile profile)
    {
        writer.WriteStartObject();
        writer.WriteNumber("schemaVersion", profile.SchemaVersion);
        WriteEnum(writer, "fulfillmentMode", profile.FulfillmentMode);
        WriteEnum(writer, "eventDeploymentMode", profile.EventDeploymentMode);
        WriteNullableEnum(writer, "infrastructurePlacement", profile.InfrastructurePlacement);
        WriteNullableEnum(writer, "releaseChannel", profile.ReleaseChannel);
        WriteString(writer, "eventVersion", profile.EventVersion);
        WriteNullableEnum(writer, "resourceProfile", profile.ResourceProfile);
        WriteNullableEnum(writer, "keycloakMode", profile.KeycloakMode);
        WriteNullableEnum(writer, "authorizationMode", profile.AuthorizationMode);
        WriteNullableEnum(writer, "storageMode", profile.StorageMode);
        WriteNullableEnum(writer, "emailMode", profile.EmailMode);
        WriteNullableEnum(writer, "backupProfile", profile.BackupProfile);
        WriteDomains(writer, profile.Domains);
        writer.WritePropertyName("allowedModules");
        writer.WriteStartArray();
        foreach (var module in profile.AllowedModules.OrderBy(module => module.Key, StringComparer.Ordinal))
        {
            writer.WriteStringValue(module.Key);
        }

        writer.WriteEndArray();
        if (profile.ProviderTenantCountCeiling is int ceiling)
        {
            writer.WriteNumber("providerTenantCountCeiling", ceiling);
        }
        else
        {
            writer.WriteNull("providerTenantCountCeiling");
        }

        WriteTenantDefaults(writer, profile.TenantDefaults);
        WriteSecrets(writer, profile.Secrets);
        writer.WriteEndObject();
    }

    private static void WriteDomains(Utf8JsonWriter writer, EventDomainSettings? domains)
    {
        writer.WritePropertyName("domains");
        if (domains is null)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStartObject();
        writer.WriteString("publicBaseUri", domains.PublicBaseUri.AbsoluteUri);
        writer.WriteString("tenantHostname", domains.TenantHostname);
        WriteString(writer, "adminHostname", domains.AdminHostname);
        writer.WriteEndObject();
    }

    private static void WriteTenantDefaults(
        Utf8JsonWriter writer,
        EventTenantProvisioningDefaults? defaults)
    {
        writer.WritePropertyName("tenantDefaults");
        if (defaults is null)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStartObject();
        writer.WriteString("planKey", defaults.PlanKey);
        writer.WriteString("planVersionId", defaults.PlanVersionId);
        WriteString(writer, "subdomain", defaults.Subdomain);
        WriteString(writer, "customDomain", defaults.CustomDomain);
        WriteString(writer, "brandingDisplayName", defaults.BrandingDisplayName);
        WriteUri(writer, "brandingLogoUrl", defaults.BrandingLogoUrl);
        WriteUri(writer, "brandingFaviconUrl", defaults.BrandingFaviconUrl);
        WriteUri(writer, "brandingCustomCssUrl", defaults.BrandingCustomCssUrl);
        writer.WritePropertyName("quotaPolicies");
        writer.WriteStartArray();
        foreach (var quota in defaults.QuotaPolicies.OrderBy(quota => quota.Key, StringComparer.Ordinal))
        {
            writer.WriteStartObject();
            writer.WriteString("key", quota.Key);
            writer.WriteNumber("defaultLimit", quota.DefaultLimit);
            writer.WriteNumber("maximumLimit", quota.MaximumLimit);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WritePropertyName("initialSettings");
        writer.WriteStartArray();
        foreach (var setting in defaults.InitialSettings.OrderBy(setting => setting.Key, StringComparer.Ordinal))
        {
            writer.WriteStartObject();
            writer.WriteString("key", setting.Key);
            WriteEnum(writer, "valueKind", setting.ValueKind);
            writer.WriteString("value", setting.Value);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteSecrets(
        Utf8JsonWriter writer,
        CustomerProvisioningSecretReferences? secrets)
    {
        writer.WritePropertyName("secrets");
        if (secrets is null)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStartObject();
        writer.WriteString("databaseCredentials", secrets.DatabaseCredentials);
        writer.WriteString("setupToken", secrets.SetupToken);
        writer.WriteString("keycloakClientSecret", secrets.KeycloakClientSecret);
        WriteString(writer, "keycloakAdmin", secrets.KeycloakAdmin);
        WriteString(writer, "keycloakDatabase", secrets.KeycloakDatabase);
        WriteString(writer, "objectStorage", secrets.ObjectStorage);
        WriteString(writer, "smtp", secrets.Smtp);
        WriteString(writer, "redis", secrets.Redis);
        WriteString(writer, "authorization", secrets.Authorization);
        writer.WriteEndObject();
    }

    private static void WriteEnum<T>(Utf8JsonWriter writer, string name, T value)
        where T : struct, Enum =>
        writer.WriteString(name, value.ToString());

    private static void WriteNullableEnum<T>(Utf8JsonWriter writer, string name, T? value)
        where T : struct, Enum
    {
        if (value is null)
        {
            writer.WriteNull(name);
        }
        else
        {
            WriteEnum(writer, name, value.Value);
        }
    }

    private static void WriteString(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is null)
        {
            writer.WriteNull(name);
        }
        else
        {
            writer.WriteString(name, value);
        }
    }

    private static void WriteUri(Utf8JsonWriter writer, string name, Uri? value) =>
        WriteString(writer, name, value?.AbsoluteUri);
}
