// ABOUTME: Creates one transactional callback delivery and outbox pointer for approved onboarding events.
// ABOUTME: Canonical payloads contain only stable IDs, lifecycle state, safe relative URLs, correlation, and time.

using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Messaging;
using Event.ControlPlane.Domain.Onboarding;

namespace Event.ControlPlane.Application.Features.Onboarding;

public sealed class ClientOnboardingCallbackEnqueuer(
    ICallbackSubscriptionRepository subscriptions,
    IClientOnboardingCallbackDeliveryRepository deliveries,
    IOutboxRepository outbox,
    IUuidGenerator uuidGenerator)
{
    public const string OutboxEventType = "client-onboarding.callback";
    public const int MaximumDeliveryAttempts = 5;

    public async Task<Guid?> EnqueueAsync(
        ClientOnboardingOrder order,
        ClientOnboardingOrderEvent orderEvent,
        CancellationToken cancellationToken)
    {
        var eventType = MapExternalEventType(orderEvent.Kind);
        if (eventType is null || order.CallbackSubscriptionId is not { } subscriptionId)
        {
            return null;
        }

        if (await deliveries.GetByEventIdAsync(orderEvent.Id, cancellationToken) is { } existing)
        {
            return existing.Id;
        }

        var subscription = await subscriptions.GetAsync(
            order.PartnerAccountId,
            subscriptionId,
            cancellationToken);
        if (subscription is null
            || subscription.CustomerAccountId != order.CustomerAccountId
            || subscription.Status != CallbackSubscriptionStatus.Active)
        {
            return null;
        }

        var deliveryId = uuidGenerator.New();
        var payload = BuildPayload(deliveryId, subscription.Id, order, orderEvent, eventType);
        var payloadHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)))
            .ToLowerInvariant();
        var delivery = ClientOnboardingCallbackDelivery.Create(
            deliveryId,
            order.PartnerAccountId,
            order.CustomerAccountId,
            subscription.Id,
            order.Id,
            orderEvent.Id,
            eventType,
            orderEvent.State,
            payload,
            payloadHash,
            orderEvent.CorrelationId,
            orderEvent.OccurredAt,
            MaximumDeliveryAttempts);
        await deliveries.AddAsync(delivery, cancellationToken);
        await outbox.AddAsync(
            OutboxMessage.Create(
                delivery.Id,
                nameof(ClientOnboardingCallbackDelivery),
                delivery.Id,
                OutboxEventType,
                BuildOutboxPointer(delivery.Id, delivery.EventId),
                MaximumDeliveryAttempts,
                orderEvent.OccurredAt),
            cancellationToken);
        return delivery.Id;
    }

    public static string? MapExternalEventType(ClientOnboardingOrderEventKind kind) => kind switch
    {
        ClientOnboardingOrderEventKind.AwaitingApproval => "client_onboarding.accepted",
        ClientOnboardingOrderEventKind.Approved => "client_onboarding.approved",
        ClientOnboardingOrderEventKind.ExecutionScheduled => "client_onboarding.provisioning",
        ClientOnboardingOrderEventKind.RetryScheduled => "client_onboarding.retried",
        ClientOnboardingOrderEventKind.WaitingForProvider => "client_onboarding.waiting_for_provider",
        ClientOnboardingOrderEventKind.WaitingForEventRegistration =>
            "client_onboarding.waiting_for_registration",
        ClientOnboardingOrderEventKind.WaitingForTenantProvisioning =>
            "client_onboarding.waiting_for_tenant",
        ClientOnboardingOrderEventKind.Completed => "client_onboarding.completed",
        ClientOnboardingOrderEventKind.Failed => "client_onboarding.failed",
        ClientOnboardingOrderEventKind.Cancelled => "client_onboarding.cancelled",
        _ => null
    };

    private static string BuildPayload(
        Guid deliveryId,
        Guid subscriptionId,
        ClientOnboardingOrder order,
        ClientOnboardingOrderEvent orderEvent,
        string eventType)
    {
        var orderUrl = $"/api/client-onboarding/{order.Id:D}";
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", ClientOnboardingCallbackDelivery.CurrentSchemaVersion);
            writer.WriteString("eventId", orderEvent.Id);
            writer.WriteString("eventType", eventType);
            writer.WriteString("deliveryId", deliveryId);
            writer.WriteString("subscriptionId", subscriptionId);
            writer.WriteString("onboardingOrderId", order.Id);
            writer.WriteString("customerAccountId", order.CustomerAccountId);
            writer.WriteString("state", orderEvent.State.ToString());
            writer.WriteString("statusUrl", orderUrl);
            writer.WriteString("eventsUrl", $"{orderUrl}/events");
            if (orderEvent.OperationId is null)
            {
                writer.WriteNull("operationStatusUrl");
            }
            else
            {
                writer.WriteString("operationStatusUrl", $"{orderUrl}/operation");
            }

            writer.WriteString("deliveryStatusUrl", $"/api/callback-deliveries/{deliveryId:D}");
            writer.WriteString("correlationId", orderEvent.CorrelationId);
            writer.WriteString("occurredAt", orderEvent.OccurredAt);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static string BuildOutboxPointer(Guid deliveryId, Guid eventId)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("deliveryId", deliveryId);
            writer.WriteString("eventId", eventId);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
