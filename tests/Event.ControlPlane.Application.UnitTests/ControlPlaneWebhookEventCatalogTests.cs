// ABOUTME: Verifies the bounded external onboarding event catalog and canonical webhook envelope.
// ABOUTME: Locks event parity, metadata, minimal schemas, examples, and forbidden sensitive fields before Svix delivery.

using System.Text.Json;
using Event.ControlPlane.Application.Features.Onboarding;
using Event.ControlPlane.Application.Webhooks;
using Event.ControlPlane.Domain.Onboarding;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class ControlPlaneWebhookEventCatalogTests
{
    private static readonly string[] ExpectedEventTypes =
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

    [Test]
    public async Task Catalog_ContainsExactlyTheTenApprovedExternalEvents()
    {
        await Assert.That(ControlPlaneWebhookEventCatalog.Events.Select(entry => entry.EventType))
            .IsEquivalentTo(ExpectedEventTypes);
        await Assert.That(ControlPlaneWebhookEventCatalog.Events.Select(entry => entry.Trigger).Distinct())
            .Count().IsEqualTo(10);
        await Assert.That(ControlPlaneWebhookEventCatalog.Find(ClientOnboardingOrderEventKind.Created))
            .IsNull();

        await Assert.That(ControlPlaneWebhookEventCatalog.Events.Select(entry => entry.Trigger))
            .IsEquivalentTo(Enum.GetValues<ClientOnboardingOrderEventKind>()
                .Where(kind => kind != ClientOnboardingOrderEventKind.Created));
    }

    [Test]
    public async Task Definitions_DeclareOwnershipRecipientTriggerCompatibilityAndExample()
    {
        foreach (var definition in ControlPlaneWebhookEventCatalog.Events)
        {
            await Assert.That(definition.Owner).IsEqualTo("client_onboarding_order");
            await Assert.That(definition.Recipient).IsEqualTo("partner_automation");
            await Assert.That(definition.SchemaVersion).IsEqualTo(1);
            await Assert.That(definition.CompatibilityPolicy).IsEqualTo("additive-only");
            await Assert.That(definition.Example.EventType).IsEqualTo(definition.EventType);
            await Assert.That(definition.Example.SchemaVersion).IsEqualTo(definition.SchemaVersion);
            await Assert.That(definition.Example.EventId.Version).IsEqualTo(7);
            await Assert.That(definition.Example.PartnerId.Version).IsEqualTo(7);
            await Assert.That(definition.Example.CustomerId!.Value.Version).IsEqualTo(7);
            await Assert.That(definition.Example.CorrelationId.Length).IsLessThanOrEqualTo(200);
        }
    }

    [Test]
    public async Task EnvelopeAndDataSchemas_ContainOnlyApprovedFields()
    {
        string[] envelopeProperties =
        [
            "Data",
            "EventId",
            "EventType",
            "SchemaVersion",
            "OccurredAt",
            "PartnerId",
            "CustomerId",
            "CorrelationId"
        ];
        string[] dataProperties =
        [
            "OnboardingOrderId",
            "State",
            "StatusUrl",
            "EventsUrl",
            "OperationId",
            "OperationStatusUrl",
            "ManagedEventInstanceId",
            "ManagedTenantBindingId",
            "FailureCode"
        ];

        await Assert.That(typeof(ControlPlaneWebhookEnvelope).GetProperties().Select(property => property.Name))
            .IsEquivalentTo(envelopeProperties);
        await Assert.That(typeof(ControlPlaneWebhookData).GetProperties().Select(property => property.Name))
            .IsEquivalentTo(dataProperties);

        string[] forbidden =
        [
            "deliveryId",
            "subscriptionId",
            "deliveryStatusUrl",
            "credential",
            "token",
            "providerResponse",
            "externalReference",
            "email",
            "phone",
            "profileHash",
            "preflightHash"
        ];
        foreach (var definition in ControlPlaneWebhookEventCatalog.Events)
        {
            var json = JsonSerializer.Serialize(definition.Example);
            foreach (var field in forbidden)
            {
                await Assert.That(json).DoesNotContain(field, StringComparison.OrdinalIgnoreCase);
            }

            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            await Assert.That(root.TryGetProperty("data", out var data)).IsTrue();
            await Assert.That(root.TryGetProperty("onboardingOrderId", out _)).IsFalse();
            await Assert.That(data.TryGetProperty("onboardingOrderId", out _)).IsTrue();
            await Assert.That(data.TryGetProperty("statusUrl", out _)).IsTrue();
        }
    }

    [Test]
    public async Task Envelope_RejectsUnknownEventsWrongVersionsAndUnboundedCorrelation()
    {
        var definition = ControlPlaneWebhookEventCatalog.Events[0];
        var example = definition.Example;

        await Assert.That(() => new ControlPlaneWebhookEnvelope(
                example.EventId,
                "client_onboarding.health",
                1,
                example.OccurredAt,
                example.PartnerId,
                example.CustomerId,
                example.CorrelationId,
                example.Data))
            .Throws<ArgumentException>();
        await Assert.That(() => new ControlPlaneWebhookEnvelope(
                example.EventId,
                example.EventType,
                2,
                example.OccurredAt,
                example.PartnerId,
                example.CustomerId,
                example.CorrelationId,
                example.Data))
            .Throws<ArgumentException>();
        await Assert.That(() => new ControlPlaneWebhookEnvelope(
                example.EventId,
                example.EventType,
                1,
                example.OccurredAt,
                example.PartnerId,
                example.CustomerId,
                new string('x', 201),
                example.Data))
            .Throws<ArgumentException>();
    }
}
