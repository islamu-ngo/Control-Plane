// ABOUTME: Defines whether a managed Event instance was provisioned or adopted.
// ABOUTME: Keeps deployment provenance explicit for instance lifecycle invariants.

namespace Event.ControlPlane.Domain.Deployments;

public enum ManagedEventInstanceOrigin
{
    Provisioned,
    Adopted
}
