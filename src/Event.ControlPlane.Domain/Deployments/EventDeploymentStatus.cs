// ABOUTME: Defines the draft, active, and archived deployment intent lifecycle.
// ABOUTME: Keeps persisted deployment status names stable outside the aggregate implementation.

namespace Event.ControlPlane.Domain.Deployments;

public enum EventDeploymentStatus
{
    Draft,
    Active,
    Archived
}
