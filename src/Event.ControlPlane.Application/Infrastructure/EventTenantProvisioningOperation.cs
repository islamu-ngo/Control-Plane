// ABOUTME: Represents the current state of an Event tenant provisioning operation.
// ABOUTME: Captures identity, outcome, cancellation, correlation, and lifecycle timestamps.

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record EventTenantProvisioningOperation(
    Guid OperationId,
    string ExternalRequestId,
    string ExternalCustomerReference,
    string TenantSlug,
    EventTenantProvisioningStatus Status,
    Guid? TenantId,
    Guid? TenantAdministratorUserId,
    string? FailureCode,
    string? CorrelationId,
    bool CanCancel,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? FailedAt,
    DateTimeOffset? CancelledAt);
