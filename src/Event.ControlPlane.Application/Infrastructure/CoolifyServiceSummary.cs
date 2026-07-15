// ABOUTME: Represents the provider-neutral service data returned by Coolify.
// ABOUTME: Exposes only service identity and placement fields required by Application.

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record CoolifyServiceSummary(
    int Id,
    string Uuid,
    string? Name,
    int EnvironmentId,
    int ServerId,
    string? ServiceType);
