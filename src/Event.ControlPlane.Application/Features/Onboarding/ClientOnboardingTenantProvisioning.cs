// ABOUTME: Builds the closed Event tenant request and canonicalizes immutable preflight evidence.
// ABOUTME: Keeps preview and execution bound to the same profile, request, target, and Event policy result.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Onboarding;

namespace Event.ControlPlane.Application.Features.Onboarding;

public sealed record ClientOnboardingTenantPreflightEvidence(
    string Json,
    string PreflightHash,
    string PolicyEvidenceHash,
    string PreviewHash);

public sealed class ClientOnboardingTenantProvisioning
{
    public static readonly TimeSpan PreviewLifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan MaximumSnapshotAge = TimeSpan.FromMinutes(5);

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    public EventTenantProvisioningRequest BuildRequest(
        Guid customerAccountId,
        CustomerProvisioningProfileRevision profileRevision,
        ClientTenantProvisioningInput tenant,
        string requestHash)
    {
        if (customerAccountId.Version != 7)
        {
            throw new ArgumentException("A UUIDv7 customer identifier is required.", nameof(customerAccountId));
        }
        ArgumentNullException.ThrowIfNull(profileRevision);
        ArgumentNullException.ThrowIfNull(tenant);
        var administrator = tenant.Administrator
            ?? throw new ArgumentException("A tenant administrator is required.", nameof(tenant));
        var profile = profileRevision.Profile;
        if (profile.FulfillmentMode != ClientFulfillmentMode.TenantInExistingInstance
            || profile.TenantDefaults is not { } defaults)
        {
            throw new ArgumentException("A tenant-in-existing profile is required.", nameof(profileRevision));
        }

        var settings = defaults.InitialSettings.Select(setting =>
            new Event.ControlPlane.Application.Infrastructure.EventTenantInitialSetting(
            setting.Key,
            setting.ValueKind == EventTenantSettingValueKind.String
                ? JsonSerializer.Serialize(setting.Value, SerializerOptions)
                : setting.Value)).ToArray();
        return new EventTenantProvisioningRequest(
            $"cp:{requestHash}",
            $"cp:{customerAccountId:D}",
            tenant.TenantName,
            tenant.TenantSlug,
            administrator,
            new EventTenantPlan(
                defaults.PlanKey,
                defaults.PlanVersionId,
                defaults.QuotaPolicies.Select(quota =>
                    new EventTenantQuota(quota.Key, quota.DefaultLimit)).ToArray()),
            profile.AllowedModules.Select(module => module.Key).ToArray(),
            defaults.Subdomain is null && defaults.CustomDomain is null
                ? null
                : new EventTenantDomainIntent(defaults.Subdomain, defaults.CustomDomain),
            new EventTenantBrandingIntent(
                defaults.BrandingDisplayName,
                defaults.BrandingLogoUrl,
                defaults.BrandingFaviconUrl,
                defaults.BrandingCustomCssUrl),
            settings,
            new EventTenantProvisioningCallback($"cp:{requestHash[..32]}", null));
    }

    public ClientTenantProvisioningInput ReadTenantIntent(string json) =>
        JsonSerializer.Deserialize<ClientTenantProvisioningInput>(json, SerializerOptions)
        ?? throw new JsonException("The tenant onboarding intent is empty.");

    public ClientOnboardingTenantPreflightEvidence Canonicalize(
        Guid targetManagedInstanceId,
        string requestHash,
        string profileHash,
        EventTenantProvisioningPreflight preflight)
    {
        var normalized = preflight with
        {
            Blockers = preflight.Blockers.OrderBy(blocker => blocker.Code, StringComparer.Ordinal).ToArray(),
            ResolvedPlan = preflight.ResolvedPlan! with
            {
                Quotas = preflight.ResolvedPlan.Quotas.OrderBy(quota => quota.Key, StringComparer.Ordinal).ToArray()
            },
            AcceptedModules = preflight.AcceptedModules.Order(StringComparer.Ordinal).ToArray(),
            AcceptedSettings = preflight.AcceptedSettings.OrderBy(setting => setting.Key, StringComparer.Ordinal).ToArray()
        };
        var json = JsonSerializer.Serialize(normalized, SerializerOptions);
        var policyJson = JsonSerializer.Serialize(new
        {
            normalized.SchemaVersion,
            normalized.ManagementApiVersion,
            normalized.EventVersion,
            normalized.ManagedInstanceId,
            normalized.EventInstanceId,
            normalized.DeploymentMode,
            normalized.RegistrationState,
            normalized.NormalizedRequestHash,
            normalized.TenantSlug,
            normalized.Ready,
            normalized.RequiresSchedulingRevalidation,
            normalized.Blockers,
            normalized.ResolvedPlan,
            normalized.AcceptedModules,
            normalized.AcceptedDomain,
            normalized.AcceptedBranding,
            normalized.AcceptedSettings,
            normalized.CorrelationId
        }, SerializerOptions);
        var preflightHash = Hash(json);
        var policyHash = Hash(policyJson);
        var previewHash = Hash(string.Join(
            '\n',
            targetManagedInstanceId.ToString("D"),
            requestHash,
            profileHash,
            preflightHash,
            policyHash));
        return new(json, preflightHash, policyHash, previewHash);
    }

    public ApplicationError? ValidateReady(
        ManagedEventInstance instance,
        CustomerProvisioningProfileRevision profileRevision,
        EventTenantProvisioningRequest request,
        EventTenantProvisioningPreflight preflight)
    {
        var defaults = profileRevision.Profile.TenantDefaults!;
        if (!preflight.Ready
            || preflight.Blockers.Count != 0
            || !preflight.RequiresSchedulingRevalidation
            || preflight.SchemaVersion != 1
            || preflight.ManagedInstanceId != instance.Id
            || preflight.EventInstanceId != instance.EventInstanceId
            || preflight.Capacity is null
            || preflight.ResolvedPlan is null
            || preflight.CorrelationId is null
            || preflight.DeploymentMode != EventDeploymentMode.MultiTenant
            || !string.Equals(preflight.RegistrationState, "Registered", StringComparison.Ordinal)
            || !string.Equals(preflight.ManagementApiVersion, instance.ManagementApiVersion, StringComparison.Ordinal)
            || !string.Equals(preflight.EventVersion, instance.EventVersion, StringComparison.Ordinal)
            || !string.Equals(preflight.TenantSlug, request.TenantSlug, StringComparison.Ordinal)
            || !string.Equals(preflight.CorrelationId, request.Callback?.CorrelationId, StringComparison.Ordinal))
        {
            return Conflict(
                "event_tenant_preflight_not_ready",
                "The Event tenant preflight is blocked or does not match the selected instance.");
        }

        var capacity = preflight.Capacity!;
        var providerCeiling = profileRevision.Profile.ProviderTenantCountCeiling!.Value;
        if (!capacity.ProvisioningAvailable
            || capacity.AvailableSlots <= 0
            || (long)capacity.ActiveTenants + capacity.ReservedOperations >= providerCeiling)
        {
            return Conflict(
                "event_tenant_capacity_exhausted",
                "The Event or approved provider tenant capacity is exhausted.");
        }

        if (!string.Equals(preflight.ResolvedPlan!.Key, defaults.PlanKey, StringComparison.Ordinal)
            || preflight.ResolvedPlan.VersionId != defaults.PlanVersionId
            || !preflight.ResolvedPlan.Quotas
                .OrderBy(quota => quota.Key, StringComparer.Ordinal)
                .SequenceEqual(request.Plan.Quotas.OrderBy(quota => quota.Key, StringComparer.Ordinal))
            || !preflight.AcceptedModules.Order(StringComparer.Ordinal)
                .SequenceEqual(request.ApprovedModules.Order(StringComparer.Ordinal))
            || preflight.AcceptedDomain != request.Domain
            || preflight.AcceptedBranding?.DisplayName != (request.Branding?.DisplayName ?? request.TenantName)
            || preflight.AcceptedBranding?.LogoUrl != request.Branding?.LogoUrl
            || preflight.AcceptedBranding?.FaviconUrl != request.Branding?.FaviconUrl
            || preflight.AcceptedBranding?.CustomCssUrl != request.Branding?.CustomCssUrl)
        {
            return Conflict(
                "event_tenant_policy_mismatch",
                "The Event-resolved tenant policy does not match the approved customer profile.");
        }

        return null;
    }

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static ApplicationError Conflict(string code, string message) =>
        new(code, ApplicationErrorCategory.Conflict, message);
}
