// ABOUTME: Represents requested subdomain or custom-domain intent for an Event tenant.
// ABOUTME: Keeps tenant routing choices explicit in provisioning contracts.

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record EventTenantDomainIntent(string? Subdomain, string? CustomDomain);
