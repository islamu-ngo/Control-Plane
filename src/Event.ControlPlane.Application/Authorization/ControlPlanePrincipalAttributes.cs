// ABOUTME: Defines the principal attributes required by Control Plane authorization catalog entries.
// ABOUTME: Preserves the flags used to build fail-closed authorization requests for each caller kind.

namespace Event.ControlPlane.Application.Authorization;

[Flags]
public enum ControlPlanePrincipalAttributes
{
    None = 0,
    Authenticated = 1,
    Subject = 2,
    OperatorAccountId = 4,
    OperatorStatus = 8,
    OperatorRoles = 16,
    Scopes = 32,
    SupportGrantId = 64,
    PartnerAccountId = 128
}
