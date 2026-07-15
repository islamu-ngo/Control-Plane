// ABOUTME: Defines the supported closed fleet ordering choices.
// ABOUTME: Preserves the existing public enum values and ordering.

namespace Event.ControlPlane.Application.Features.Fleet;

public enum FleetSort
{
    UpdatedDescending,
    NameAscending,
    HealthAscending
}
