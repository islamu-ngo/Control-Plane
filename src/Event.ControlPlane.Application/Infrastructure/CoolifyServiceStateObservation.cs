// ABOUTME: Represents the observed state and reconciliation drift of a Coolify service.
// ABOUTME: Derives determinate and desired-state matches from stable drift codes.

using Event.ControlPlane.Domain.Observability;

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record CoolifyServiceStateObservation(
    string ObservedStateHash,
    IReadOnlyList<ProviderReconciliationDriftCode> DriftCodes)
{
    public bool IsIndeterminate => DriftCodes.Any(ProviderReconciliationEvidenceCodes.IsIndeterminate);
    public bool MatchesDesiredState => !IsIndeterminate && DriftCodes.Count == 0;
}
