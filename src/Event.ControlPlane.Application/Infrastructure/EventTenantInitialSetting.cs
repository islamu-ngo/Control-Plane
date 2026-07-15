// ABOUTME: Represents an initial configuration value requested for an Event tenant.
// ABOUTME: Carries the setting key and serialized JSON value for provisioning.

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record EventTenantInitialSetting(string Key, string JsonValue);
