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
    Guid? CallbackSubscriptionId = null,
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
    Guid? CallbackSubscriptionId,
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
    Guid? CallbackSubscriptionId,
    bool HasDeadLetteredCallbackDelivery,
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
        bool hasDeadLetteredCallbackDelivery,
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
            order.CallbackSubscriptionId,
            hasDeadLetteredCallbackDelivery,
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

public sealed record PreviewClientOnboardingCommand(
    ClientOnboardingRequestInput? Request,
    string IdempotencyKey)
    : IRequest<CommandResult<ClientOnboardingPreviewView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingCreate;
}

public sealed record CreateClientOnboardingCommand(
    ClientOnboardingRequestInput? Request,
    string IdempotencyKey)
    : IRequest<CommandResult<ClientOnboardingOrderView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingCreate;
}

public sealed record GetClientOnboardingOrderQuery(Guid OnboardingOrderId)
    : IRequest<CommandResult<ClientOnboardingOrderView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingRead;
}

public sealed record GetClientOnboardingEventsQuery(Guid OnboardingOrderId)
    : IRequest<CommandResult<ClientOnboardingEventCollectionView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingRead;
}

public sealed record GetClientOnboardingOperationQuery(Guid OnboardingOrderId)
    : IRequest<CommandResult<ClientOnboardingOperationView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingRead;
}

public sealed record ApproveClientOnboardingCommand(Guid OnboardingOrderId, string IdempotencyKey)
    : IRequest<CommandResult<ClientOnboardingOrderView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingCreate;
}

public sealed record ExecuteClientOnboardingCommand(Guid OnboardingOrderId, string IdempotencyKey)
    : IRequest<CommandResult<ClientOnboardingOrderView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingCreate;
}

public sealed record CancelClientOnboardingCommand(Guid OnboardingOrderId, string IdempotencyKey)
    : IRequest<CommandResult<ClientOnboardingOrderView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingCancel;
}

public sealed record RetryClientOnboardingCommand(Guid OnboardingOrderId, string IdempotencyKey)
    : IRequest<CommandResult<ClientOnboardingOrderView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingCreate;
}

internal sealed record CanonicalClientOnboardingRequest(
    ClientOnboardingRequestInput Request,
    string Json,
    string Hash,
    byte[] HashBytes);

public sealed class ClientOnboardingRequestCanonicalizer
{
    internal CanonicalClientOnboardingRequest Canonicalize(ClientOnboardingRequestInput request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var normalized = request with
        {
            ExternalSource = request.ExternalSource.Trim().ToLowerInvariant(),
            ExternalReference = request.ExternalReference.Trim(),
            ExpectedProfileHash = request.ExpectedProfileHash.Trim()
        };

        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("customerAccountId", normalized.CustomerAccountId);
            writer.WriteString("externalSource", normalized.ExternalSource);
            writer.WriteString("externalReference", normalized.ExternalReference);
            writer.WriteNumber("profileRevision", normalized.ProfileRevision);
            writer.WriteString("expectedProfileHash", normalized.ExpectedProfileHash);
            writer.WriteString("fulfillmentMode", normalized.FulfillmentMode.ToString());
            writer.WriteString("eventDeploymentMode", normalized.EventDeploymentMode.ToString());
            if (normalized.InfrastructurePlacement is { } placement)
            {
                writer.WriteString("infrastructurePlacement", placement.ToString());
            }
            else
            {
                writer.WriteNull("infrastructurePlacement");
            }

            if (normalized.TargetManagedInstanceId is { } targetId)
            {
                writer.WriteString("targetManagedInstanceId", targetId);
            }
            else
            {
                writer.WriteNull("targetManagedInstanceId");
            }

            if (normalized.DedicatedDeploymentId is { } deploymentId)
            {
                writer.WriteString("dedicatedDeploymentId", deploymentId);
            }
            else
            {
                writer.WriteNull("dedicatedDeploymentId");
            }

            if (normalized.CallbackSubscriptionId is { } callbackSubscriptionId)
            {
                writer.WriteString("callbackSubscriptionId", callbackSubscriptionId);
            }
            else
            {
                writer.WriteNull("callbackSubscriptionId");
            }

            writer.WritePropertyName("tenant");
            WriteTenant(writer, normalized.Tenant);

            writer.WriteEndObject();
        }

        var bytes = buffer.WrittenSpan.ToArray();
        var hashBytes = SHA256.HashData(bytes);
        return new(
            normalized,
            Encoding.UTF8.GetString(bytes),
            Convert.ToHexString(hashBytes).ToLowerInvariant(),
            hashBytes);
    }

    internal static byte[] HashMutation(string route, Guid orderId) =>
        SHA256.HashData(Encoding.UTF8.GetBytes($"{route}\n{orderId:D}"));

    public static string CanonicalizeTenantIntent(ClientTenantProvisioningInput tenant)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            WriteTenant(writer, tenant);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static void WriteTenant(Utf8JsonWriter writer, ClientTenantProvisioningInput? tenant)
    {
        if (tenant is null)
        {
            writer.WriteNullValue();
            return;
        }

        var administrator = tenant.Administrator
            ?? throw new ArgumentException("A tenant administrator is required.", nameof(tenant));

        writer.WriteStartObject();
        writer.WriteString("tenantName", tenant.TenantName.Trim());
        writer.WriteString("tenantSlug", tenant.TenantSlug.Trim().ToLowerInvariant());
        writer.WritePropertyName("administrator");
        writer.WriteStartObject();
        if (administrator.ExternalIdentity is { } identity)
        {
            writer.WritePropertyName("externalIdentity");
            writer.WriteStartObject();
            writer.WriteString("identityProvider", identity.IdentityProvider.Trim());
            writer.WriteString("subject", identity.Subject.Trim());
            writer.WriteString("email", identity.Email.Trim().ToLowerInvariant());
            writer.WriteString("firstName", identity.FirstName.Trim());
            writer.WriteString("lastName", identity.LastName.Trim());
            WriteOptional(writer, "displayName", identity.DisplayName);
            writer.WriteBoolean("emailVerified", identity.EmailVerified);
            writer.WriteEndObject();
        }
        else
        {
            writer.WriteNull("externalIdentity");
        }

        if (administrator.Invitation is { } invitation)
        {
            writer.WritePropertyName("invitation");
            writer.WriteStartObject();
            writer.WriteString("email", invitation.Email.Trim().ToLowerInvariant());
            writer.WriteString("firstName", invitation.FirstName.Trim());
            writer.WriteString("lastName", invitation.LastName.Trim());
            WriteOptional(writer, "displayName", invitation.DisplayName);
            writer.WriteEndObject();
        }
        else
        {
            writer.WriteNull("invitation");
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static void WriteOptional(Utf8JsonWriter writer, string name, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            writer.WriteNull(name);
        }
        else
        {
            writer.WriteString(name, value.Trim());
        }
    }
}
