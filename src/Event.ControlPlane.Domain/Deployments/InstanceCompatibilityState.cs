// ABOUTME: Defines the observed compatibility state of a managed Event instance.
// ABOUTME: Keeps compatibility outcomes typed and separate from trust decisions.

namespace Event.ControlPlane.Domain.Deployments;

public enum InstanceCompatibilityState
{
    Unknown,
    Compatible,
    UpgradeRequired,
    Unsupported
}
