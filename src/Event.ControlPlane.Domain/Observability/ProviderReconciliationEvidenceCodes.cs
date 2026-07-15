// ABOUTME: Classifies provider reconciliation drift codes whose evidence is indeterminate.
// ABOUTME: Centralizes the closed classification shared by reconciliation snapshots and application ports.

namespace Event.ControlPlane.Domain.Observability;

public static class ProviderReconciliationEvidenceCodes
{
    public static bool IsIndeterminate(ProviderReconciliationDriftCode code) =>
        code is ProviderReconciliationDriftCode.ServiceEnvironmentIndeterminate
            or ProviderReconciliationDriftCode.ServiceDomainsIndeterminate;
}
