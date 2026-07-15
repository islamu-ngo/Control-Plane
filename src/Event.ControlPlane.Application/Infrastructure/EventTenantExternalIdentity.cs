// ABOUTME: Represents the external identity of a tenant administrator.
// ABOUTME: Captures verified identity-provider attributes needed for provisioning.

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record EventTenantExternalIdentity(
    string IdentityProvider,
    string Subject,
    string Email,
    string FirstName,
    string LastName,
    string? DisplayName,
    bool EmailVerified);
