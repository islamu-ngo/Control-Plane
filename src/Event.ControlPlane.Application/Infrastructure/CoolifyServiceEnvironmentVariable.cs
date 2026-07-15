// ABOUTME: Represents an environment variable applied to a Coolify service.
// ABOUTME: Marks secret values without exposing provider DTOs to Application.

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record CoolifyServiceEnvironmentVariable(
    string Key,
    string Value,
    bool IsSecret);
