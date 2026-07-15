// ABOUTME: Defines the bounded external onboarding event catalog and provider-neutral webhook envelope.
// ABOUTME: Freezes ownership, recipients, triggers, compatibility, examples, and minimal non-sensitive payload fields.

using System.Collections.ObjectModel;
using System.Text.Json.Serialization;
using Event.ControlPlane.Domain.Common;
using Event.ControlPlane.Domain.Onboarding;

namespace Event.ControlPlane.Application.Webhooks;

public static class ControlPlaneWebhookEventCatalog
{
    public const int CurrentSchemaVersion = 1;
    public const string CompatibilityPolicy = "additive-only";
    public const string Owner = "client_onboarding_order";
    public const string Recipient = "partner_automation";

    private static readonly HashSet<string> EventTypes =
    [
        "client_onboarding.accepted",
        "client_onboarding.approved",
        "client_onboarding.provisioning",
        "client_onboarding.retried",
        "client_onboarding.waiting_for_provider",
        "client_onboarding.waiting_for_registration",
        "client_onboarding.waiting_for_tenant",
        "client_onboarding.completed",
        "client_onboarding.failed",
        "client_onboarding.cancelled"
    ];

    private static readonly ReadOnlyCollection<ControlPlaneWebhookEventDefinition> Definitions =
        Array.AsReadOnly(
        [
            Define(
                ClientOnboardingOrderEventKind.AwaitingApproval,
                "client_onboarding.accepted",
                ClientOnboardingOrderState.AwaitingApproval),
            Define(
                ClientOnboardingOrderEventKind.Approved,
                "client_onboarding.approved",
                ClientOnboardingOrderState.Approved),
            Define(
                ClientOnboardingOrderEventKind.ExecutionScheduled,
                "client_onboarding.provisioning",
                ClientOnboardingOrderState.Executing,
                operation: true),
            Define(
                ClientOnboardingOrderEventKind.RetryScheduled,
                "client_onboarding.retried",
                ClientOnboardingOrderState.Executing,
                operation: true),
            Define(
                ClientOnboardingOrderEventKind.WaitingForProvider,
                "client_onboarding.waiting_for_provider",
                ClientOnboardingOrderState.WaitingForProvider,
                operation: true),
            Define(
                ClientOnboardingOrderEventKind.WaitingForEventRegistration,
                "client_onboarding.waiting_for_registration",
                ClientOnboardingOrderState.WaitingForEventRegistration,
                operation: true),
            Define(
                ClientOnboardingOrderEventKind.WaitingForTenantProvisioning,
                "client_onboarding.waiting_for_tenant",
                ClientOnboardingOrderState.WaitingForTenantProvisioning,
                operation: true),
            Define(
                ClientOnboardingOrderEventKind.Completed,
                "client_onboarding.completed",
                ClientOnboardingOrderState.Completed,
                managedEventInstance: true),
            Define(
                ClientOnboardingOrderEventKind.Failed,
                "client_onboarding.failed",
                ClientOnboardingOrderState.Failed,
                failureCode: "provisioning_failed"),
            Define(
                ClientOnboardingOrderEventKind.Cancelled,
                "client_onboarding.cancelled",
                ClientOnboardingOrderState.Cancelled)
        ]);

    public static IReadOnlyList<ControlPlaneWebhookEventDefinition> Events => Definitions;

    public static ControlPlaneWebhookEventDefinition? Find(ClientOnboardingOrderEventKind trigger) =>
        Definitions.SingleOrDefault(definition => definition.Trigger == trigger);

    internal static bool IsKnownEventType(string eventType) => EventTypes.Contains(eventType);

    private static ControlPlaneWebhookEventDefinition Define(
        ClientOnboardingOrderEventKind trigger,
        string eventType,
        ClientOnboardingOrderState state,
        bool operation = false,
        bool managedEventInstance = false,
        string? failureCode = null)
    {
        var orderId = Id(100);
        var orderUrl = $"/api/client-onboarding/{orderId:D}";
        var example = new ControlPlaneWebhookEnvelope(
            Id((int)trigger + 1),
            eventType,
            CurrentSchemaVersion,
            new DateTimeOffset(2026, 7, 15, 12, (int)trigger, 0, TimeSpan.Zero),
            Id(101),
            Id(102),
            $"onboarding-{trigger.ToString().ToLowerInvariant()}",
            new ControlPlaneWebhookData(
                orderId,
                state.ToString(),
                orderUrl,
                $"{orderUrl}/events",
                operation ? Id(103) : null,
                operation ? $"{orderUrl}/operation" : null,
                managedEventInstance ? Id(104) : null,
                null,
                failureCode));
        return new(
            eventType,
            trigger,
            Owner,
            Recipient,
            CurrentSchemaVersion,
            CompatibilityPolicy,
            example);
    }

    private static Guid Id(int suffix) =>
        Guid.Parse($"01982222-0000-7000-8000-{suffix:D12}");
}

public sealed record ControlPlaneWebhookEventDefinition(
    string EventType,
    ClientOnboardingOrderEventKind Trigger,
    string Owner,
    string Recipient,
    int SchemaVersion,
    string CompatibilityPolicy,
    ControlPlaneWebhookEnvelope Example);

public sealed class ControlPlaneWebhookEnvelope
{
    public ControlPlaneWebhookEnvelope(
        Guid eventId,
        string eventType,
        int schemaVersion,
        DateTimeOffset occurredAt,
        Guid partnerId,
        Guid? customerId,
        string correlationId,
        ControlPlaneWebhookData data)
    {
        EventId = DomainIdentity.RequireVersion7(eventId, nameof(eventId));
        EventType = Required(eventType, 100, nameof(eventType));
        if (!ControlPlaneWebhookEventCatalog.IsKnownEventType(EventType))
        {
            throw new ArgumentException("The webhook event type is not approved.", nameof(eventType));
        }

        if (schemaVersion != ControlPlaneWebhookEventCatalog.CurrentSchemaVersion)
        {
            throw new ArgumentException("The webhook schema version is not approved.", nameof(schemaVersion));
        }

        SchemaVersion = schemaVersion;
        OccurredAt = UtcTime.Require(occurredAt, nameof(occurredAt));
        PartnerId = DomainIdentity.RequireVersion7(partnerId, nameof(partnerId));
        CustomerId = customerId is null
            ? null
            : DomainIdentity.RequireVersion7(customerId.Value, nameof(customerId));
        CorrelationId = Required(correlationId, 200, nameof(correlationId));
        Data = data ?? throw new ArgumentNullException(nameof(data));
    }

    [JsonPropertyName("eventId")]
    public Guid EventId { get; }

    [JsonPropertyName("eventType")]
    public string EventType { get; }

    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; }

    [JsonPropertyName("occurredAt")]
    public DateTimeOffset OccurredAt { get; }

    [JsonPropertyName("partnerId")]
    public Guid PartnerId { get; }

    [JsonPropertyName("customerId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? CustomerId { get; }

    [JsonPropertyName("correlationId")]
    public string CorrelationId { get; }

    [JsonPropertyName("data")]
    public ControlPlaneWebhookData Data { get; }

    private static string Required(string? value, int maximumLength, string parameterName)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrEmpty(normalized) || normalized.Length > maximumLength)
        {
            throw new ArgumentException("A bounded value is required.", parameterName);
        }

        return normalized;
    }
}

public sealed record ControlPlaneWebhookData(
    [property: JsonPropertyName("onboardingOrderId")] Guid OnboardingOrderId,
    [property: JsonPropertyName("state")] string State,
    [property: JsonPropertyName("statusUrl")] string StatusUrl,
    [property: JsonPropertyName("eventsUrl")] string EventsUrl,
    [property: JsonPropertyName("operationId")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? OperationId,
    [property: JsonPropertyName("operationStatusUrl")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? OperationStatusUrl,
    [property: JsonPropertyName("managedEventInstanceId")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ManagedEventInstanceId,
    [property: JsonPropertyName("managedTenantBindingId")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ManagedTenantBindingId,
    [property: JsonPropertyName("failureCode")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FailureCode);
