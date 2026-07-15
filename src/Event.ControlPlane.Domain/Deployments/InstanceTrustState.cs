// ABOUTME: Defines the independent trust lifecycle of a managed Event instance.
// ABOUTME: Keeps trust state distinct from registration and compatibility observations.

namespace Event.ControlPlane.Domain.Deployments;

public enum InstanceTrustState
{
    Untrusted,
    Trusted,
    Revoked
}
