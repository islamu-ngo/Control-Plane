// ABOUTME: Represents management capabilities advertised by a managed Event instance.
// ABOUTME: Includes instance identity, versions, registration, and tenant capacity.

using Event.ControlPlane.Domain.Deployments;

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record EventManagementCapabilities(
    string ManagementApiVersion,
    string EventVersion,
    EventDeploymentMode DeploymentMode,
    Guid EventInstanceId,
    string RegistrationState,
    IReadOnlySet<string> Capabilities,
    EventTenantProvisioningCapacity? TenantProvisioningCapacity);
