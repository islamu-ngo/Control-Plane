// ABOUTME: Centralizes deterministic provider resource names shared by preview and execution.
// ABOUTME: Prevents approved preview identities from drifting when durable operations resume.

namespace Event.ControlPlane.Application.Features.Deployments;

public static class EventDeploymentResourceNaming
{
    public static string Prefix(Guid deploymentId) => $"event-{deploymentId:N}";
}
