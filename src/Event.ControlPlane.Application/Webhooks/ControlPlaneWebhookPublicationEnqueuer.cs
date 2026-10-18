// ABOUTME: Builds deterministic onboarding webhook bytes and stages durable publication intent.
// ABOUTME: Enforces event identity and duplicate evidence without invoking any delivery provider.

using System.Security.Cryptography;
using System.Diagnostics;
using System.Text.Json;
using Event.ControlPlane.Application.Observability;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Webhooks;

namespace Event.ControlPlane.Application.Webhooks;

public sealed record ControlPlaneWebhookCanonicalPayload(
    Guid EventId,
    string IdempotencyKey,
    byte[] Bytes,
    string PayloadHash)
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = false
    };

    public static ControlPlaneWebhookCanonicalPayload? Create(
        ClientOnboardingOrder order,
        ClientOnboardingOrderEvent orderEvent)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(orderEvent);
        var definition = ControlPlaneWebhookEventCatalog.Find(orderEvent.Kind);
        if (definition is null)
        {
            return null;
        }

        var orderUrl = $"/api/client-onboarding/{order.Id:D}";
        var completed = orderEvent.Kind == ClientOnboardingOrderEventKind.Completed;
        var envelope = new ControlPlaneWebhookEnvelope(
            orderEvent.Id,
            definition.EventType,
            definition.SchemaVersion,
            orderEvent.OccurredAt,
            order.PartnerAccountId,
            order.CustomerAccountId,
            orderEvent.CorrelationId,
            new ControlPlaneWebhookData(
                order.Id,
                orderEvent.State.ToString(),
                orderUrl,
                $"{orderUrl}/events",
                orderEvent.OperationId,
                orderEvent.OperationId is null ? null : $"{orderUrl}/operation",
                completed ? order.ResultManagedInstanceId : null,
                completed ? order.ResultManagedTenantBindingId : null,
                orderEvent.Kind == ClientOnboardingOrderEventKind.Failed ? orderEvent.Code : null));
        var bytes = JsonSerializer.SerializeToUtf8Bytes(envelope, SerializerOptions);
        return new(
            orderEvent.Id,
            orderEvent.Id.ToString("D"),
            bytes,
            Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
    }
}

public sealed class ControlPlaneWebhookPublicationEnqueuer(
    IOutboundWebhookPublicationRepository publications)
{
    public const string OwnerType = "client_onboarding_order";

    public async Task<Guid?> EnqueueAsync(
        ClientOnboardingOrder order,
        ClientOnboardingOrderEvent orderEvent,
        CancellationToken cancellationToken)
    {
        var payload = ControlPlaneWebhookCanonicalPayload.Create(order, orderEvent);
        if (payload is null)
        {
            return null;
        }

        string? traceParent = Activity.Current is { IdFormat: ActivityIdFormat.W3C } current
            && current.Id is { Length: <= OutboundWebhookPublication.MaximumTraceParentLength }
                ? current.Id
                : null;
        using var activity = ControlPlaneTelemetry.StartWebhookActivity(
            "webhook.enqueue",
            orderEvent.CorrelationId,
            orderEvent.Id,
            ControlPlaneWebhookEventCatalog.Find(orderEvent.Kind)!.EventType);

        var existing = await publications.GetByIdempotencyKeyAsync(
            OwnerType,
            order.Id,
            payload.IdempotencyKey,
            cancellationToken)
            ?? await publications.GetByIdAsync(payload.EventId, cancellationToken);
        if (existing is not null)
        {
            await VerifyExistingAsync(existing, order, orderEvent, payload, cancellationToken);
            activity?.SetTag("outcome", "duplicate");
            ControlPlaneTelemetry.RecordWebhookEnqueue(existing.EventType, duplicate: true);
            return existing.Id;
        }

        var publication = OutboundWebhookPublication.Create(
            payload.EventId,
            order.PartnerAccountId,
            order.CustomerAccountId,
            OwnerType,
            order.Id,
            payload.IdempotencyKey,
            ControlPlaneWebhookEventCatalog.Find(orderEvent.Kind)!.EventType,
            ControlPlaneWebhookEventCatalog.CurrentSchemaVersion,
            payload.PayloadHash,
            payload.Bytes.Length,
            orderEvent.CorrelationId,
            traceParent,
            orderEvent.OccurredAt);
        await publications.AddAsync(publication, payload.Bytes, cancellationToken);
        activity?.SetTag("outcome", "created");
        ControlPlaneTelemetry.RecordWebhookEnqueue(publication.EventType, duplicate: false);
        return publication.Id;
    }

    private async Task VerifyExistingAsync(
        OutboundWebhookPublication existing,
        ClientOnboardingOrder order,
        ClientOnboardingOrderEvent orderEvent,
        ControlPlaneWebhookCanonicalPayload payload,
        CancellationToken cancellationToken)
    {
        var bytes = await publications.GetCanonicalPayloadAsync(existing.Id, cancellationToken);
        var definition = ControlPlaneWebhookEventCatalog.Find(orderEvent.Kind)!;
        if (existing.Id != payload.EventId
            || existing.PartnerAccountId != order.PartnerAccountId
            || existing.CustomerAccountId != order.CustomerAccountId
            || existing.OwnerType != OwnerType
            || existing.OwnerId != order.Id
            || existing.IdempotencyKey != payload.IdempotencyKey
            || existing.EventType != definition.EventType
            || existing.SchemaVersion != definition.SchemaVersion
            || existing.PayloadHash != payload.PayloadHash
            || existing.PayloadLength != payload.Bytes.Length
            || existing.CorrelationId != orderEvent.CorrelationId
            || bytes is null
            || !bytes.AsSpan().SequenceEqual(payload.Bytes))
        {
            throw new InvalidOperationException(
                "Existing webhook publication evidence conflicts with the durable business event.");
        }
    }
}
