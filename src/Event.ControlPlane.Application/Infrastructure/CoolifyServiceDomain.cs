// ABOUTME: Represents a domain assigned to a named Coolify service.
// ABOUTME: Carries only the service name and externally visible URL.

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record CoolifyServiceDomain(string ServiceName, string Url);
