// ABOUTME: Represents upgrade readiness observed before changing a managed Event instance.
// ABOUTME: Captures target versions, health, registration, blockers, and assessment time.

using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Observability;

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record EventUpgradePreflight(
    Guid ManagedInstanceId,
    Guid EventInstanceId,
    EventDeploymentMode DeploymentMode,
    string CurrentEventVersion,
    string TargetEventVersion,
    string CurrentManagementApiVersion,
    string TargetManagementApiVersion,
    string RegistrationState,
    InstanceHealthState HealthState,
    bool Ready,
    IReadOnlyList<EventUpgradeBlocker> Blockers,
    DateTimeOffset ObservedAt);
