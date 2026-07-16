// ABOUTME: Defines strict provisioning-profile request bodies and their Application input mapping.
// ABOUTME: Preserves the closed enum, domain, quota, setting, and secret-reference payload contract.

using System.Text.Json.Serialization;
using Event.ControlPlane.Application.Features.Customers;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Onboarding;

namespace Event.ControlPlane.API.Customers;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreateCustomerProvisioningProfileRequest
{
    public required CustomerProvisioningProfileRequest? Profile { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CloneCustomerProvisioningProfileRequest
{
    public required string ExpectedSourceProfileHash { get; init; }
    public CustomerProvisioningProfileRequest? ReplacementProfile { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ApproveCustomerProvisioningProfileRequest
{
    public required string ExpectedProfileHash { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CustomerProvisioningProfileRequest
{
    public required int SchemaVersion { get; init; }
    public required ClientFulfillmentMode FulfillmentMode { get; init; }
    public required EventDeploymentMode EventDeploymentMode { get; init; }
    public InfrastructurePlacement? InfrastructurePlacement { get; init; }
    public EventReleaseChannel? ReleaseChannel { get; init; }
    public string? EventVersion { get; init; }
    public EventResourceProfile? ResourceProfile { get; init; }
    public EventKeycloakMode? KeycloakMode { get; init; }
    public EventAuthorizationMode? AuthorizationMode { get; init; }
    public CustomerProvisioningStorageModeRequest? StorageMode { get; init; }
    public EventEmailMode? EmailMode { get; init; }
    public EventBackupProfile? BackupProfile { get; init; }
    public CustomerProvisioningDomainsRequest? Domains { get; init; }
    public required IReadOnlyList<string?>? AllowedModuleKeys { get; init; }
    public int? ProviderTenantCountCeiling { get; init; }
    public CustomerTenantProvisioningDefaultsRequest? TenantDefaults { get; init; }
    public CustomerProvisioningSecretReferencesRequest? Secrets { get; init; }

    public CustomerProvisioningProfileInput ToInput() =>
        new(
            SchemaVersion,
            FulfillmentMode,
            EventDeploymentMode,
            InfrastructurePlacement,
            ReleaseChannel,
            EventVersion,
            ResourceProfile,
            KeycloakMode,
            AuthorizationMode,
            StorageMode is null
                ? null
                : (CustomerProvisioningStorageMode)(int)StorageMode.Value,
            EmailMode,
            BackupProfile,
            Domains?.ToInput(),
            AllowedModuleKeys,
            ProviderTenantCountCeiling,
            TenantDefaults?.ToInput(),
            Secrets?.ToInput());
}

public enum CustomerProvisioningStorageModeRequest
{
    LocalPersistent,
    ManagedMinio,
    ExternalS3Compatible
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CustomerProvisioningDomainsRequest
{
    public required Uri PublicBaseUri { get; init; }
    public required string TenantHostname { get; init; }
    public string? AdminHostname { get; init; }

    public CustomerProvisioningDomainsInput ToInput() =>
        new(PublicBaseUri, TenantHostname, AdminHostname);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CustomerProvisioningSecretReferencesRequest
{
    public required string DatabaseCredentials { get; init; }
    public required string SetupToken { get; init; }
    public required string KeycloakClientSecret { get; init; }
    public string? KeycloakAdmin { get; init; }
    public string? KeycloakDatabase { get; init; }
    public string? ObjectStorage { get; init; }
    public string? Smtp { get; init; }
    public string? Redis { get; init; }
    public string? Authorization { get; init; }

    public CustomerProvisioningSecretReferencesInput ToInput() =>
        new(
            DatabaseCredentials,
            SetupToken,
            KeycloakClientSecret,
            KeycloakAdmin,
            KeycloakDatabase,
            ObjectStorage,
            Smtp,
            Redis,
            Authorization);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CustomerTenantProvisioningDefaultsRequest
{
    public required string PlanKey { get; init; }
    public required Guid PlanVersionId { get; init; }
    public required IReadOnlyList<CustomerTenantQuotaPolicyRequest?>? QuotaPolicies { get; init; }
    public string? Subdomain { get; init; }
    public string? CustomDomain { get; init; }
    public string? BrandingDisplayName { get; init; }
    public Uri? BrandingLogoUrl { get; init; }
    public Uri? BrandingFaviconUrl { get; init; }
    public Uri? BrandingCustomCssUrl { get; init; }
    public required IReadOnlyList<CustomerTenantInitialSettingRequest?>? InitialSettings { get; init; }

    public CustomerTenantProvisioningDefaultsInput ToInput() =>
        new(
            PlanKey,
            PlanVersionId,
            QuotaPolicies?.Select(value => value?.ToInput()).ToArray(),
            Subdomain,
            CustomDomain,
            BrandingDisplayName,
            BrandingLogoUrl,
            BrandingFaviconUrl,
            BrandingCustomCssUrl,
            InitialSettings?.Select(value => value?.ToInput()).ToArray());
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CustomerTenantQuotaPolicyRequest
{
    public required string Key { get; init; }
    public required long DefaultLimit { get; init; }
    public required long MaximumLimit { get; init; }

    public CustomerTenantQuotaPolicyInput ToInput() => new(Key, DefaultLimit, MaximumLimit);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CustomerTenantInitialSettingRequest
{
    public required string Key { get; init; }
    public required EventTenantSettingValueKind ValueKind { get; init; }
    public required string Value { get; init; }

    public CustomerTenantInitialSettingInput ToInput() => new(Key, ValueKind, Value);
}
