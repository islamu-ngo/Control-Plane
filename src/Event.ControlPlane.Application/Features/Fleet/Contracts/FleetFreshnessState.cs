// ABOUTME: Defines snapshot freshness states used by fleet projections.
// ABOUTME: Preserves the existing public enum values and ordering.

namespace Event.ControlPlane.Application.Features.Fleet;

public enum FleetFreshnessState
{
    Unknown,
    Fresh,
    Stale
}
