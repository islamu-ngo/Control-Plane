// ABOUTME: Represents the provider-neutral project data returned by Coolify.
// ABOUTME: Exposes only the fields required by Control Plane use cases.

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record CoolifyProjectSummary(int Id, string Uuid, string? Name);
