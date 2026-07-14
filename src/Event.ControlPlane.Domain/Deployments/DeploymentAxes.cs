// ABOUTME: Defines Event runtime mode and dedicated-instance infrastructure placement as independent axes.
// ABOUTME: Prevents provider placement from implying how an Event instance resolves tenants.

namespace Event.ControlPlane.Domain.Deployments;

public enum EventDeploymentMode
{
    SingleTenant = 1,
    MultiTenant = 2
}

public enum InfrastructurePlacement
{
    ExistingManagedResources = 1,
    IsolatedProjectOnSharedServer = 2,
    DedicatedServer = 3
}
