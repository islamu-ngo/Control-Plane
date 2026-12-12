// ABOUTME: Represents invitation details for a tenant administrator without an external identity.
// ABOUTME: Carries the administrator's contact and display attributes for provisioning.

namespace ControlPlane.Application.Infrastructure;

public sealed record EventTenantAdministratorInvitation(
    string Email,
    string FirstName,
    string LastName,
    string? DisplayName);
