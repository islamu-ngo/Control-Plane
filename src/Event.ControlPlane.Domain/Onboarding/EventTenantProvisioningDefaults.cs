// ABOUTME: Defines immutable Event tenant defaults embedded in a customer provisioning profile.
// ABOUTME: Bounds quotas, branding, domains, and typed initial settings with stable ordering.

using Event.ControlPlane.Domain.Common;
using Event.ControlPlane.Domain.Deployments;

namespace Event.ControlPlane.Domain.Onboarding;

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
