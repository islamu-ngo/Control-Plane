// ABOUTME: Defines the desired provider-neutral shape of a Coolify service.
// ABOUTME: Captures placement, Compose content, and domain assignments for reconciliation.

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record CoolifyServiceDefinition(
    string ProjectUuid,
    string EnvironmentUuid,
    string ServerUuid,
    string Name,
    string Description,
    string DockerCompose,
    IReadOnlyList<CoolifyServiceDomain> Domains);
