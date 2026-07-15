// ABOUTME: Defines operator lifecycle and role actions advertised by account projections.
// ABOUTME: Preserves the existing enum values and ordering.

namespace Event.ControlPlane.Application.Features.Operators;

public enum OperatorAction
{
    Activate,
    Enable,
    Disable,
    GrantRole,
    RevokeRole
}
