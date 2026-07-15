// ABOUTME: Defines one managed-instance row in the fleet operations projection.
// ABOUTME: Contains only local account, deployment, health, provider, and freshness state.

using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Observability;

namespace Event.ControlPlane.Application.Features.Fleet;

public sealed record FleetInstanceView(
    Guid Id,
    Guid CustomerAccountId,
    string CustomerDisplayName,
    AccountStatus CustomerStatus,
    Guid? DeploymentId,
    string DisplayName,
    EventDeploymentMode EventDeploymentMode,
    ManagedEventEnvironment Environment,
    InstanceRegistrationState RegistrationState,
    InstanceTrustState TrustState,
    InstanceCompatibilityState CompatibilityState,
    InstanceHealthState HealthState,
    FleetProviderState ProviderState,
    FleetFreshnessState FreshnessState,
    int OpenIncidentCount,
    DateTimeOffset? ObservedAt,
    DateTimeOffset UpdatedAt);
