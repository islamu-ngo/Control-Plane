// ABOUTME: Produces deterministic customer provisioning profile JSON and its SHA-256 binding.
// ABOUTME: Preserves property order, ordinal collection ordering, nulls, enum names, and URI formatting.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Event.ControlPlane.Domain.Deployments;

namespace Event.ControlPlane.Domain.Onboarding;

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
