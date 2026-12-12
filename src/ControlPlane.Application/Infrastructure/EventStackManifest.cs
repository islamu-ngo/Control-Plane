// ABOUTME: Defines the rendered deployment manifest for an Event stack.
// ABOUTME: Bundles Compose content, environment variables, and service domains.

namespace ControlPlane.Application.Infrastructure;

public sealed record EventStackManifest(
    string DockerCompose,
    IReadOnlyList<CoolifyServiceEnvironmentVariable> EnvironmentVariables,
    IReadOnlyList<CoolifyServiceDomain> Domains);
