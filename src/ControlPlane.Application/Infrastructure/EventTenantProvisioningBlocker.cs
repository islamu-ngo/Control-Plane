// ABOUTME: Represents a stable reason that blocks Event tenant provisioning.
// ABOUTME: Carries a machine-readable code and human-readable message.

namespace ControlPlane.Application.Infrastructure;

public sealed record EventTenantProvisioningBlocker(string Code, string Message);
