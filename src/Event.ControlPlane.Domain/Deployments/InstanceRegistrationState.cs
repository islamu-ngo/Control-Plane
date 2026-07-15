// ABOUTME: Defines whether a managed Event instance is pending, registered, or revoked.
// ABOUTME: Keeps registration lifecycle names stable across persistence and API contracts.

namespace Event.ControlPlane.Domain.Deployments;

public enum InstanceRegistrationState
{
    Pending,
    Registered,
    Revoked
}
