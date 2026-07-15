// ABOUTME: Defines complete tenant provisioning intent sent to a managed Event instance.
// ABOUTME: Carries customer identity, administrator, plan, modules, domain, branding, and settings.

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record EventTenantProvisioningRequest(
    string ExternalRequestId,
    string ExternalCustomerReference,
    string TenantName,
    string TenantSlug,
    EventTenantAdministrator Administrator,
    EventTenantPlan Plan,
    IReadOnlyList<string> ApprovedModules,
    EventTenantDomainIntent? Domain,
    EventTenantBrandingIntent? Branding,
    IReadOnlyList<EventTenantInitialSetting> InitialSettings,
    EventTenantProvisioningCallback? Callback);
