// ABOUTME: Represents upgrade verification observed after changing a managed Event instance.
// ABOUTME: Captures expected versions, health, registration, blockers, and observation time.

using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Observability;

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record EventUpgradePostflight(
    Guid ManagedInstanceId,
    Guid EventInstanceId,
    EventDeploymentMode DeploymentMode,
    string CurrentEventVersion,
    string ExpectedEventVersion,
    string CurrentManagementApiVersion,
    string ExpectedManagementApiVersion,
    string RegistrationState,
    InstanceHealthState HealthState,
    bool Verified,
    IReadOnlyList<EventUpgradeBlocker> Blockers,
    DateTimeOffset ObservedAt);
