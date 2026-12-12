// ABOUTME: Represents status observed from a managed Event instance.
// ABOUTME: Captures deployment, version, registration, health, and observation time.

using ControlPlane.Domain.Deployments;
using ControlPlane.Domain.Observability;

namespace ControlPlane.Application.Infrastructure;

public sealed record EventInstanceStatus(
    Guid EventInstanceId,
    EventDeploymentMode DeploymentMode,
    string EventVersion,
    string ManagementApiVersion,
    string RegistrationState,
    InstanceHealthState HealthState,
    DateTimeOffset ObservedAt);
