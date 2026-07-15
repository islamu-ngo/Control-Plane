// ABOUTME: Defines production and staging environments for managed Event instances.
// ABOUTME: Keeps environment names stable across domain, persistence, and transport contracts.

namespace Event.ControlPlane.Domain.Deployments;

public enum ManagedEventEnvironment
{
    Production,
    Staging
}
