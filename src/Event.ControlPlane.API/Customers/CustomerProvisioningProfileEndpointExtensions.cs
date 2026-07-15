// ABOUTME: Exposes human-operator governance for customer provisioning profile revisions.
// ABOUTME: Accepts strict closed profile bodies and returns hash-bound HAL resources without secret values.

using System.Text.Json.Serialization;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Features.Customers;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Onboarding;
using MediatR;

namespace Event.ControlPlane.API.Customers;

public static class CustomerProvisioningProfileEndpointExtensions
{
    public static WebApplication MapCustomerProvisioningProfileEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/customers/{customerAccountId:guid}/provisioning-profiles")
            .AddEndpointFilter<ControlPlaneHalAuthorizationFilter>()
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)
            .WithTags("Customer Provisioning Profiles");

        group.MapPost("", async (
                Guid customerAccountId,
                CreateCustomerProvisioningProfileRequest request,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new CreateCustomerProvisioningProfileCommand(
                        customerAccountId,
                        request.Profile?.ToInput()),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Created(
                    ResourcePath(value.CustomerAccountId, value.Revision),
                    CustomerProvisioningProfileRevisionResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Create, HttpMethods.Post)
            .WithName("CreateCustomerProvisioningProfile")
            .WithSummary("Creates the first immutable customer provisioning profile revision")
            .Produces<CustomerProvisioningProfileRevisionResource>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapGet("", async (
                Guid customerAccountId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new ListCustomerProvisioningProfilesQuery(customerAccountId),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    CustomerProvisioningProfileRevisionCollectionResource.From(customerAccountId, value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("ListCustomerProvisioningProfiles")
            .WithSummary("Lists immutable provisioning profile revisions for one owned customer")
            .Produces<CustomerProvisioningProfileRevisionCollectionResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapGet("/{revision:long}", async (
                Guid customerAccountId,
                long revision,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new GetCustomerProvisioningProfileQuery(customerAccountId, revision),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    CustomerProvisioningProfileRevisionResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("GetCustomerProvisioningProfile")
            .WithSummary("Gets one immutable customer provisioning profile revision")
            .Produces<CustomerProvisioningProfileRevisionResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/{sourceRevision:long}/clone", async (
                Guid customerAccountId,
                long sourceRevision,
                CloneCustomerProvisioningProfileRequest request,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new CloneCustomerProvisioningProfileCommand(
                        customerAccountId,
                        sourceRevision,
                        request.ExpectedSourceProfileHash,
                        request.ReplacementProfile?.ToInput()),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Created(
                    ResourcePath(value.CustomerAccountId, value.Revision),
                    CustomerProvisioningProfileRevisionResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Clone, HttpMethods.Post)
            .WithName("CloneCustomerProvisioningProfile")
            .WithSummary("Creates a new immutable revision from an exact source hash")
            .Produces<CustomerProvisioningProfileRevisionResource>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/{revision:long}/approve", async (
                Guid customerAccountId,
                long revision,
                ApproveCustomerProvisioningProfileRequest request,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new ApproveCustomerProvisioningProfileCommand(
                        customerAccountId,
                        revision,
                        request.ExpectedProfileHash),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    CustomerProvisioningProfileRevisionResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Approve, HttpMethods.Post)
            .WithName("ApproveCustomerProvisioningProfile")
            .WithSummary("Approves the exact hash of an immutable customer profile revision")
            .Produces<CustomerProvisioningProfileRevisionResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        return app;
    }

    private static string ResourcePath(Guid customerAccountId, long revision) =>
        $"/api/customers/{customerAccountId}/provisioning-profiles/{revision}";
}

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
