// ABOUTME: Represents status observed from a managed Event instance.
// ABOUTME: Captures deployment, version, registration, health, and observation time.

using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Observability;

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record EventInstanceStatus(
    Guid EventInstanceId,
    EventDeploymentMode DeploymentMode,
    string EventVersion,
    string ManagementApiVersion,
    string RegistrationState,
    InstanceHealthState HealthState,
    DateTimeOffset ObservedAt);
