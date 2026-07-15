// ABOUTME: Defines the strict partner-machine onboarding request, preview, order, and event contracts.
// ABOUTME: Canonicalizes only closed fulfillment axes and stable references for deterministic request identity.

using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Operations;
using MediatR;

namespace Event.ControlPlane.Application.Features.Onboarding;

public sealed record ClientTenantProvisioningInput(
    string TenantName,
    string TenantSlug,
    EventTenantAdministrator? Administrator);

public static class ClientOnboardingExecutionSafety
{
    public const string TenantScheduleEffectAmbiguousCode =
        "event_tenant_schedule_effect_ambiguous";

    public static bool HasUnknownTenantScheduleEffect(
        ClientOnboardingOrder order,
        ProvisioningOperation? operation) =>
        operation is not null
        && order.FulfillmentMode == ClientFulfillmentMode.TenantInExistingInstance
        && order.EventTenantProvisioningOperationId is null
        && string.Equals(
            operation.CurrentStep,
            ProvisioningOperationSteps.ScheduleTenantProvisioning,
            StringComparison.Ordinal)
        && operation.Attempts.Any(attempt =>
            string.Equals(
                attempt.Step,
                ProvisioningOperationSteps.ScheduleTenantProvisioning,
                StringComparison.Ordinal)
            && attempt.Status is OperationAttemptStatus.Running
                or OperationAttemptStatus.Abandoned);

    public static bool RequiresManualReconciliation(ProvisioningOperation? operation) =>
        operation?.ReconciliationStatus == OperationReconciliationStatus.Drifted
        && string.Equals(
            operation.TerminalErrorCode,
            TenantScheduleEffectAmbiguousCode,
            StringComparison.Ordinal);
}

public sealed record ClientOnboardingRequestInput(
    Guid CustomerAccountId,
    string ExternalSource,
    string ExternalReference,
    long ProfileRevision,
    string ExpectedProfileHash,
    ClientFulfillmentMode FulfillmentMode,
    EventDeploymentMode EventDeploymentMode,
    InfrastructurePlacement? InfrastructurePlacement,
    Guid? TargetManagedInstanceId,
    ClientTenantProvisioningInput? Tenant = null,
    Guid? PreviewId = null,
    string? ExpectedPreviewHash = null,
    Guid? DedicatedDeploymentId = null);

public sealed record ClientOnboardingPreviewView(
    Guid? PreviewId,
    Guid CustomerAccountId,
    Guid ProfileRevisionId,
    long ProfileRevision,
    string ProfileHash,
    ClientFulfillmentMode FulfillmentMode,
    EventDeploymentMode EventDeploymentMode,
    InfrastructurePlacement? InfrastructurePlacement,
    Guid? TargetManagedInstanceId,
    string RequestHash,
    string? EventNormalizedRequestHash,
    string? PreflightHash,
    string? PolicyEvidenceHash,
    string? PreviewHash,
    string? EventVersion,
    string? ManagementApiVersion,
    Guid? EventInstanceId,
    EventTenantProvisioningCapacity? Capacity,
    DateTimeOffset? AssessedAt,
    DateTimeOffset? ExpiresAt,
    bool CanCreate,
    string CorrelationId,
    Guid? DedicatedDeploymentId = null,
    Guid? DedicatedDeploymentRevisionId = null,
    long? DedicatedDeploymentRevision = null,
    string? DeploymentSpecificationHash = null,
    string? DeploymentPreviewHash = null,
    Guid? InfrastructureConnectionId = null,
    string? CapabilityEvidenceHash = null,
    string? TargetServerUuid = null);

public sealed record ClientOnboardingOrderView(
    Guid Id,
    Guid CustomerAccountId,
    string ExternalSource,
    string ExternalReference,
    Guid ProfileRevisionId,
    long ProfileRevision,
    string ProfileHash,
    Guid? PreviewId,
    string? PreflightHash,
    string? PreviewHash,
    string? ExecutionPreflightHash,
    ClientFulfillmentMode FulfillmentMode,
    Guid? TargetManagedInstanceId,
    ClientOnboardingOrderState State,
    Guid? CurrentOperationId,
    Guid? ResultManagedInstanceId,
    Guid? ResultManagedTenantBindingId,
    Guid? EventTenantProvisioningOperationId,
    Uri? InstanceAdministrationEntryUrl,
    string RequestHash,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ApprovedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? FailedAt,
    DateTimeOffset? CancelledAt,
    bool CanRead,
    bool CanApprove,
    bool CanExecute,
    bool CanCancel,
    bool CanRetry,
    string CorrelationId,
    Guid? DedicatedDeploymentId = null,
    Guid? DedicatedDeploymentRevisionId = null,
    long? DedicatedDeploymentRevision = null,
    string? DeploymentSpecificationHash = null,
    string? DeploymentPreviewHash = null,
    Guid? PreparedManagedInstanceId = null,
    Guid? EventDeploymentProvisioningOperationId = null)
{
    internal static ClientOnboardingOrderView From(
        ClientOnboardingOrder order,
        CustomerProvisioningProfileRevision profileRevision,
        Uri? instanceAdministrationEntryUrl,
        bool canRead,
        bool canApprove,
        bool canExecute,
        bool canCancel,
        bool canRetry,
        string correlationId) =>
        new(
            order.Id,
            order.CustomerAccountId,
            order.ExternalSource,
            order.ExternalReference,
            profileRevision.Id,
            profileRevision.Revision,
            profileRevision.ProfileHash,
            order.ClientOnboardingPreviewId ?? order.DedicatedOnboardingPreviewId,
            order.PreflightHash,
            order.PreviewHash,
            order.ExecutionPreflightHash,
            order.FulfillmentMode,
            order.TargetManagedInstanceId,
            order.State,
            order.CurrentOperationId,
            order.ResultManagedInstanceId,
            order.ResultManagedTenantBindingId,
            order.EventTenantProvisioningOperationId,
            instanceAdministrationEntryUrl,
            order.RequestHash,
            order.CreatedAt,
            order.UpdatedAt,
            order.ApprovedAt,
            order.CompletedAt,
            order.FailedAt,
            order.CancelledAt,
            canRead,
            canApprove,
            canExecute,
            canCancel,
            canRetry,
            correlationId,
            order.DedicatedDeploymentId,
            order.DedicatedDeploymentRevisionId,
            order.DedicatedDeploymentRevision,
            order.DeploymentSpecificationHash,
            order.DeploymentPreviewHash,
            order.PreparedManagedInstanceId,
            order.EventDeploymentProvisioningOperationId);
}

public sealed record ClientOnboardingOrderEventView(
    Guid Id,
    ClientOnboardingOrderEventKind Kind,
    ClientOnboardingOrderState State,
    string CorrelationId,
    Guid? OperationId,
    string? Code,
    DateTimeOffset OccurredAt)
{
    internal static ClientOnboardingOrderEventView From(ClientOnboardingOrderEvent orderEvent) =>
        new(
            orderEvent.Id,
            orderEvent.Kind,
            orderEvent.State,
            orderEvent.CorrelationId,
            orderEvent.OperationId,
            orderEvent.Code,
            orderEvent.OccurredAt);
}

public sealed record ClientOnboardingEventCollectionView(
    Guid OnboardingOrderId,
    IReadOnlyList<ClientOnboardingOrderEventView> Events,
    string CorrelationId);

public sealed record ClientOnboardingOperationAttemptView(
    Guid Id,
    int Number,
    string Step,
    OperationAttemptStatus Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    string? ErrorCode);

public sealed record ClientOnboardingOperationView(
    Guid Id,
    Guid OnboardingOrderId,
    ProvisioningOperationStatus Status,
    OperationReconciliationStatus ReconciliationStatus,
    string CurrentStep,
    DateTimeOffset? NextAttemptAt,
    DateTimeOffset? CancellationRequestedAt,
    string? TerminalErrorCode,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<ClientOnboardingOperationAttemptView> Attempts,
    string CorrelationId)
{
    internal static ClientOnboardingOperationView From(
        ProvisioningOperation operation,
        string correlationId) =>
        new(
            operation.Id,
            operation.ClientOnboardingOrderId!.Value,
            operation.Status,
            operation.ReconciliationStatus,
            operation.CurrentStep,
            operation.NextAttemptAt,
            operation.CancellationRequestedAt,
            operation.TerminalErrorCode,
            operation.CreatedAt,
            operation.UpdatedAt,
            operation.CompletedAt,
            operation.Attempts.Select(attempt => new ClientOnboardingOperationAttemptView(
                attempt.Id,
                attempt.Number,
                attempt.Step,
                attempt.Status,
                attempt.StartedAt,
                attempt.CompletedAt,
                attempt.ErrorCode)).ToArray(),
            correlationId);
}
