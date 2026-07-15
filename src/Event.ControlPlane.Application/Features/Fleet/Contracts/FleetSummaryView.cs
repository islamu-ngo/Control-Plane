// ABOUTME: Defines aggregate health, provider, freshness, and incident fleet counts.
// ABOUTME: Preserves the existing summary response contract.

namespace Event.ControlPlane.Application.Features.Fleet;

public sealed record FleetSummaryView(
    int Total,
    int Healthy,
    int Degraded,
    int Unavailable,
    int UnknownHealth,
    int ProviderDrifted,
    int ProviderIndeterminate,
    int Stale,
    int WithOpenIncidents);
