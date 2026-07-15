// ABOUTME: Defines the closed authorization modes available to customer provisioning profiles.
// ABOUTME: Keeps profile authorization choices independent from runtime authorization adapters.

namespace Event.ControlPlane.Domain.Onboarding;

public enum EventAuthorizationMode
{
    Local,
    ExternalCerbos
}
