// ABOUTME: Represents the provider-neutral environment data returned by Coolify.
// ABOUTME: Associates an environment with its owning Coolify project.

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record CoolifyEnvironmentSummary(
    int Id,
    string Uuid,
    string ProjectUuid,
    string? Name);
