// ABOUTME: Defines normalized provider reconciliation states used by fleet projections.
// ABOUTME: Preserves the existing public enum values and ordering.

namespace Event.ControlPlane.Application.Features.Fleet;

public enum FleetProviderState
{
    Unknown,
    Matched,
    Drifted,
    Indeterminate
}
