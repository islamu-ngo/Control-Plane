// ABOUTME: Represents the stable identifier of a Coolify resource.
// ABOUTME: Keeps provider creation results minimal and provider-neutral.

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record CoolifyResourceReference(string Uuid);
