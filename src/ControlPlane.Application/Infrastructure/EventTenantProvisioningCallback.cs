// ABOUTME: Represents optional callback correlation for tenant provisioning.
// ABOUTME: Keeps callback identity provider-neutral at the Application boundary.

namespace ControlPlane.Application.Infrastructure;

public sealed record EventTenantProvisioningCallback(
    string? CorrelationId,
    string? CallbackReference);
