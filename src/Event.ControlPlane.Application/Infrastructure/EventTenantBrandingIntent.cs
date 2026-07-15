// ABOUTME: Represents optional branding requested for an Event tenant.
// ABOUTME: Carries display and asset URLs without UI or provider dependencies.

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record EventTenantBrandingIntent(
    string? DisplayName,
    Uri? LogoUrl,
    Uri? FaviconUrl,
    Uri? CustomCssUrl);
