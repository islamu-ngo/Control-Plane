// ABOUTME: Represents a stable reason that blocks Event instance upgrade verification.
// ABOUTME: Carries a machine-readable code and human-readable message.

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record EventUpgradeBlocker(string Code, string Message);
