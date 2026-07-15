// ABOUTME: Represents optional callback correlation for tenant provisioning.
// ABOUTME: Keeps callback identity provider-neutral at the Application boundary.

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record EventTenantProvisioningCallback(
    string? CorrelationId,
    string? CallbackReference);
