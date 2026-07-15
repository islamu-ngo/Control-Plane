// ABOUTME: Defines one tenant quota default and maximum for provisioning.
// ABOUTME: Preserves the existing key and long-limit contract.

namespace Event.ControlPlane.Application.Features.Customers;

public sealed record CustomerTenantQuotaPolicyInput(
    string Key,
    long DefaultLimit,
    long MaximumLimit);
