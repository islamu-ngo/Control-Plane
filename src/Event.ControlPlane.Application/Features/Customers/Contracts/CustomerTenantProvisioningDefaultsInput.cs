// ABOUTME: Defines plan, quota, domain, branding, and setting defaults for tenant provisioning.
// ABOUTME: Preserves the existing tenant-in-instance input shape.

namespace Event.ControlPlane.Application.Features.Customers;

public sealed record CustomerTenantProvisioningDefaultsInput(
    string PlanKey,
    Guid PlanVersionId,
    IReadOnlyList<CustomerTenantQuotaPolicyInput?>? QuotaPolicies,
    string? Subdomain,
    string? CustomDomain,
    string? BrandingDisplayName,
    Uri? BrandingLogoUrl,
    Uri? BrandingFaviconUrl,
    Uri? BrandingCustomCssUrl,
    IReadOnlyList<CustomerTenantInitialSettingInput?>? InitialSettings);
