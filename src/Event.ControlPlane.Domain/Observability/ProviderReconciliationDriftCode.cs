// ABOUTME: Defines the closed provider reconciliation drift evidence vocabulary.
// ABOUTME: Keeps persisted and serialized drift identifiers stable across provider observations.

namespace Event.ControlPlane.Domain.Observability;

public enum ProviderReconciliationDriftCode
{
    ProjectIdentity,
    EnvironmentIdentity,
    ServerIdentity,
    ServiceIdentity,
    ServiceName,
    ServicePlacement,
    ServiceCompose,
    ServiceEnvironment,
    ServiceEnvironmentIndeterminate,
    ServiceDomains,
    ServiceDomainsIndeterminate
}
