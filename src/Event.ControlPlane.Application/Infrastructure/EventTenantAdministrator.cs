// ABOUTME: Represents either an external identity or invitation for a tenant administrator.
// ABOUTME: Keeps administrator provisioning intent explicit at the Application boundary.

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record EventTenantAdministrator(
    EventTenantExternalIdentity? ExternalIdentity,
    EventTenantAdministratorInvitation? Invitation);
