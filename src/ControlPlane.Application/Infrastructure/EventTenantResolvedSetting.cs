// ABOUTME: Represents a tenant setting accepted during provisioning preflight.
// ABOUTME: Captures its serialized value and whether the setting is locked.

namespace ControlPlane.Application.Infrastructure;

public sealed record EventTenantResolvedSetting(string Key, string JsonValue, bool IsLocked);
