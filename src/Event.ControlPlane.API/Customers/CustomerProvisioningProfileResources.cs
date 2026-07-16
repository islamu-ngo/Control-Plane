// ABOUTME: Shapes immutable customer provisioning-profile revisions and nested profile resources.
// ABOUTME: Emits create, clone, and approve HAL candidates from exact revision lifecycle state.

using System.Text.Json.Serialization;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Features.Customers;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Onboarding;

namespace Event.ControlPlane.API.Customers;

public sealed record CustomerProvisioningProfileRevisionCollectionResource(
    IReadOnlyList<CustomerProvisioningProfileRevisionResource> Items,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static CustomerProvisioningProfileRevisionCollectionResource From(
        Guid customerAccountId,
        IReadOnlyList<CustomerProvisioningProfileRevisionView> revisions)
    {
        var root = $"/api/customers/{customerAccountId}/provisioning-profiles";
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new(root, "GET")
        };
        if (revisions.Count == 0)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.Create,
                root,
                HttpMethods.Post,
                "customer_provisioning_profile_revision",
                resourceFacts: new CerbosResourceFacts(CustomerAccountId: customerAccountId));
        }

        return new(
            revisions.Select(CustomerProvisioningProfileRevisionResource.From).ToArray(),
            links);
    }
}

public sealed record CustomerProvisioningProfileRevisionResource(
    Guid Id,
    Guid CustomerAccountId,
    long Revision,
    Guid? BasedOnRevisionId,
    CustomerProvisioningProfileResource Profile,
    string ProfileHash,
    CustomerProvisioningProfileRevisionStatus Status,
    string CreatedByActorId,
    DateTimeOffset CreatedAt,
    string? ApprovedByActorId,
    DateTimeOffset? ApprovedAt,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    internal static string Path(Guid customerAccountId, long revision) =>
        $"/api/customers/{customerAccountId}/provisioning-profiles/{revision}";

    public static CustomerProvisioningProfileRevisionResource From(
        CustomerProvisioningProfileRevisionView revision)
    {
        var root = $"/api/customers/{revision.CustomerAccountId}/provisioning-profiles";
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new($"{root}/{revision.Revision}", "GET"),
            ["collection"] = new(root, "GET")
        };
        ControlPlaneMutationRelations.Add(
            links,
            ControlPlaneMutationRelations.Clone,
            $"{root}/{revision.Revision}/clone",
            HttpMethods.Post,
            "customer_provisioning_profile_revision",
            resourceFacts: new CerbosResourceFacts(
                revision.Id,
                CustomerAccountId: revision.CustomerAccountId,
                Status: revision.Status.ToString()));
        if (revision.Status == CustomerProvisioningProfileRevisionStatus.Draft
            && revision.Profile.SchemaVersion == CustomerProvisioningProfile.CurrentSchemaVersion)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.Approve,
                $"{root}/{revision.Revision}/approve",
                HttpMethods.Post,
                "customer_provisioning_profile_revision",
                resourceFacts: new CerbosResourceFacts(
                    revision.Id,
                    CustomerAccountId: revision.CustomerAccountId,
                    Status: revision.Status.ToString()));
        }

        return new(
            revision.Id,
            revision.CustomerAccountId,
            revision.Revision,
            revision.BasedOnRevisionId,
            CustomerProvisioningProfileResource.From(revision.Profile),
            revision.ProfileHash,
            revision.Status,
            revision.CreatedByActorId,
            revision.CreatedAt,
            revision.ApprovedByActorId,
            revision.ApprovedAt,
            links);
    }
}

public sealed record CustomerProvisioningProfileResource(
    int SchemaVersion,
    ClientFulfillmentMode FulfillmentMode,
    EventDeploymentMode EventDeploymentMode,
    InfrastructurePlacement? InfrastructurePlacement,
    EventReleaseChannel? ReleaseChannel,
    string? EventVersion,
    EventResourceProfile? ResourceProfile,
    EventKeycloakMode? KeycloakMode,
    EventAuthorizationMode? AuthorizationMode,
    CustomerProvisioningStorageMode? StorageMode,
    EventEmailMode? EmailMode,
    EventBackupProfile? BackupProfile,
    CustomerProvisioningDomainsResource? Domains,
    IReadOnlyList<string> AllowedModuleKeys,
    int? ProviderTenantCountCeiling,
    CustomerTenantProvisioningDefaultsResource? TenantDefaults,
    CustomerProvisioningSecretReferencesResource? SecretReferences)
{
    public static CustomerProvisioningProfileResource From(CustomerProvisioningProfile profile) =>
        new(
            profile.SchemaVersion,
            profile.FulfillmentMode,
            profile.EventDeploymentMode,
            profile.InfrastructurePlacement,
            profile.ReleaseChannel,
            profile.EventVersion,
            profile.ResourceProfile,
            profile.KeycloakMode,
            profile.AuthorizationMode,
            profile.StorageMode,
            profile.EmailMode,
            profile.BackupProfile,
            profile.Domains is null ? null : CustomerProvisioningDomainsResource.From(profile.Domains),
            profile.AllowedModules.Select(module => module.Key).ToArray(),
            profile.ProviderTenantCountCeiling,
            profile.TenantDefaults is null
                ? null
                : CustomerTenantProvisioningDefaultsResource.From(profile.TenantDefaults),
            profile.Secrets is null
                ? null
                : CustomerProvisioningSecretReferencesResource.From(profile.Secrets));
}

public sealed record CustomerProvisioningDomainsResource(
    Uri PublicBaseUri,
    string TenantHostname,
    string? AdminHostname)
{
    public static CustomerProvisioningDomainsResource From(EventDomainSettings domains) =>
        new(domains.PublicBaseUri, domains.TenantHostname, domains.AdminHostname);
}

public sealed record CustomerProvisioningSecretReferencesResource(
    string DatabaseCredentials,
    string SetupToken,
    string KeycloakClientSecret,
    string? KeycloakAdmin,
    string? KeycloakDatabase,
    string? ObjectStorage,
    string? Smtp,
    string? Redis,
    string? Authorization)
{
    public static CustomerProvisioningSecretReferencesResource From(
        CustomerProvisioningSecretReferences secrets) =>
        new(
            secrets.DatabaseCredentials,
            secrets.SetupToken,
            secrets.KeycloakClientSecret,
            secrets.KeycloakAdmin,
            secrets.KeycloakDatabase,
            secrets.ObjectStorage,
            secrets.Smtp,
            secrets.Redis,
            secrets.Authorization);
}

public sealed record CustomerTenantProvisioningDefaultsResource(
    string PlanKey,
    Guid PlanVersionId,
    IReadOnlyList<CustomerTenantQuotaPolicyResource> QuotaPolicies,
    string? Subdomain,
    string? CustomDomain,
    string? BrandingDisplayName,
    Uri? BrandingLogoUrl,
    Uri? BrandingFaviconUrl,
    Uri? BrandingCustomCssUrl,
    IReadOnlyList<CustomerTenantInitialSettingResource> InitialSettings)
{
    public static CustomerTenantProvisioningDefaultsResource From(
        EventTenantProvisioningDefaults defaults) =>
        new(
            defaults.PlanKey,
            defaults.PlanVersionId,
            defaults.QuotaPolicies.Select(quota => new CustomerTenantQuotaPolicyResource(
                quota.Key,
                quota.DefaultLimit,
                quota.MaximumLimit)).ToArray(),
            defaults.Subdomain,
            defaults.CustomDomain,
            defaults.BrandingDisplayName,
            defaults.BrandingLogoUrl,
            defaults.BrandingFaviconUrl,
            defaults.BrandingCustomCssUrl,
            defaults.InitialSettings.Select(setting => new CustomerTenantInitialSettingResource(
                setting.Key,
                setting.ValueKind,
                setting.Value)).ToArray());
}

public sealed record CustomerTenantQuotaPolicyResource(
    string Key,
    long DefaultLimit,
    long MaximumLimit);

public sealed record CustomerTenantInitialSettingResource(
    string Key,
    EventTenantSettingValueKind ValueKind,
    string Value);
