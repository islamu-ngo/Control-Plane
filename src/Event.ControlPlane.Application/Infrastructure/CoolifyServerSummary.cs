// ABOUTME: Represents the provider-neutral server data returned by Coolify.
// ABOUTME: Captures server identity and availability signals used by Control Plane.

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record CoolifyServerSummary(
    int Id,
    string Uuid,
    string? Name,
    bool? IsReachable,
    bool? IsUsable);
