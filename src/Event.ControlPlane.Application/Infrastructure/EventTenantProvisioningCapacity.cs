// ABOUTME: Represents tenant provisioning capacity reported by a managed Event instance.
// ABOUTME: Captures limits, current usage, availability, and any blocking condition.

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record EventTenantProvisioningCapacity(
    int MaximumTenants,
    int ActiveTenants,
    int ReservedOperations,
    int AvailableSlots,
    bool ProvisioningAvailable,
    string? BlockerCode);
