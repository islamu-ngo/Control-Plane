// ABOUTME: Defines the lifecycle states of an Event tenant provisioning operation.
// ABOUTME: Preserves stable numeric values for provider-neutral status exchange.

namespace Event.ControlPlane.Application.Infrastructure;

public enum EventTenantProvisioningStatus
{
    Pending = 1,
    Processing = 2,
    Succeeded = 3,
    Failed = 4,
    Cancelled = 5
}
