// ABOUTME: Defines one managed-instance row in the fleet operations projection.
// ABOUTME: Contains only local account, deployment, health, provider, and freshness state.

using ControlPlane.Domain.Accounts;
using ControlPlane.Domain.Deployments;
using ControlPlane.Domain.Observability;

namespace ControlPlane.Application.Features.Fleet;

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
