// ABOUTME: Verifies deterministic webhook payload construction and publication enqueue idempotency.
// ABOUTME: Proves exact bytes and identities without invoking legacy or provider delivery paths.

using System.Diagnostics;
using System.Text;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Webhooks;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Webhooks;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class ControlPlaneWebhookPublicationEnqueuerTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 15, 20, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task CanonicalPayload_IsByteStableMinimalAndUsesEventIdentity()
    {
        var (order, orderEvent) = CreateOrder();

        var first = ControlPlaneWebhookCanonicalPayload.Create(order, orderEvent);
        var second = ControlPlaneWebhookCanonicalPayload.Create(order, orderEvent);

        await Assert.That(first).IsNotNull();
        await Assert.That(second).IsNotNull();
        await Assert.That(first!.EventId).IsEqualTo(orderEvent.Id);
        await Assert.That(first.IdempotencyKey).IsEqualTo(orderEvent.Id.ToString("D"));
        await Assert.That(first.Bytes).IsEquivalentTo(second!.Bytes);
        await Assert.That(first.PayloadHash).IsEqualTo(second.PayloadHash);

        var json = Encoding.UTF8.GetString(first.Bytes);
        await Assert.That(json).IsEqualTo(
            $"{{\"eventId\":\"{orderEvent.Id:D}\",\"eventType\":\"client_onboarding.accepted\",\"schemaVersion\":1,\"occurredAt\":\"2026-07-15T20:00:00+00:00\",\"partnerId\":\"{order.PartnerAccountId:D}\",\"customerId\":\"{order.CustomerAccountId:D}\",\"correlationId\":\"correlation-1\",\"data\":{{\"onboardingOrderId\":\"{order.Id:D}\",\"state\":\"AwaitingApproval\",\"statusUrl\":\"/api/client-onboarding/{order.Id:D}\",\"eventsUrl\":\"/api/client-onboarding/{order.Id:D}/events\"}}}}");
        foreach (var forbidden in new[]
                 {
                     "deliveryId", "subscriptionId", "endpoint", "secret", "apiKey",
                     "providerResponse", "actorId", "externalReference"
                 })
        {
            await Assert.That(json).DoesNotContain(forbidden);
        }
    }

    [Test]
    public async Task Enqueue_DeduplicatesIdenticalEventAndRejectsConflictingEvidence()
    {
        var (order, orderEvent) = CreateOrder();
        var repository = new PublicationRepository();
        var enqueuer = new ControlPlaneWebhookPublicationEnqueuer(repository);

        var first = await enqueuer.EnqueueAsync(order, orderEvent, CancellationToken.None);
        var second = await enqueuer.EnqueueAsync(order, orderEvent, CancellationToken.None);

        await Assert.That(first).IsEqualTo(orderEvent.Id);
        await Assert.That(second).IsEqualTo(orderEvent.Id);
        await Assert.That(repository.AddCount).IsEqualTo(1);

        repository.Payload = Encoding.UTF8.GetBytes("{}");
        await Assert.That(async () =>
                await enqueuer.EnqueueAsync(order, orderEvent, CancellationToken.None))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task Enqueue_PersistsBusinessCorrelationAndDurableTraceParent()
    {
        var activities = new System.Collections.Concurrent.ConcurrentBag<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name is "todo18.api" or "Event.ControlPlane",
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) =>
                ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activities.Add
        };
        ActivitySource.AddActivityListener(listener);
        using var apiSource = new ActivitySource("todo18.api");
        using Activity? api = apiSource.StartActivity(
            "api.mutation",
            ActivityKind.Server,
            default(ActivityContext));
        var (order, orderEvent) = CreateOrder();
        var repository = new PublicationRepository();

        await new ControlPlaneWebhookPublicationEnqueuer(repository)
            .EnqueueAsync(order, orderEvent, CancellationToken.None);

        await Assert.That(repository.Publication).IsNotNull();
        await Assert.That(repository.Publication!.CorrelationId).IsEqualTo("correlation-1");
        await Assert.That(repository.Publication.TraceParent).IsEqualTo(api!.Id);
        await Assert.That(activities.Any(activity =>
            activity.OperationName == "webhook.enqueue"
            && activity.TraceId == api!.TraceId
            && Equals(
                activity.GetTagItem("webhook.correlation_id"),
                repository.Publication.CorrelationId))).IsTrue();
    }

    [Test]
    public async Task Enqueue_IgnoresInternalCreatedEvent()
    {
        var (order, _) = CreateOrder();
        var created = order.Events[0];
        var repository = new PublicationRepository();

        var result = await new ControlPlaneWebhookPublicationEnqueuer(repository)
            .EnqueueAsync(order, created, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(repository.AddCount).IsEqualTo(0);
    }

    private static (ClientOnboardingOrder Order, ClientOnboardingOrderEvent Event) CreateOrder()
    {
        var order = ClientOnboardingOrder.Create(
            Id(1),
            Id(2),
            Id(3),
            "erp",
            "private-reference",
            ClientFulfillmentSelection.Create(
                ClientFulfillmentMode.DedicatedInstance,
                EventDeploymentMode.SingleTenant,
                InfrastructurePlacement.DedicatedServer,
                null),
            Id(4),
            new ClientOnboardingExecutionBinding(
                Id(5),
                new string('b', 64),
                new string('c', 64),
                new string('d', 64),
                Id(6),
                Id(7),
                1,
                new string('e', 64),
                new string('f', 64)),
            new string('a', 64),
            "partner-machine",
            Now);
        order.AppendEvent(Id(8), ClientOnboardingOrderEventKind.Created, "partner-machine",
            "correlation-1", null, null, Now);
        order.MarkPreviewed(Now);
        order.AwaitApproval(Now);
        order.AppendEvent(Id(9), ClientOnboardingOrderEventKind.AwaitingApproval, "partner-machine",
            "correlation-1", null, null, Now);
        return (order, order.Events[^1]);
    }

    private static Guid Id(int suffix) =>
        Guid.Parse($"019b1234-5700-7000-8000-{suffix:D12}");

    private sealed class PublicationRepository : IOutboundWebhookPublicationRepository
    {
        private OutboundWebhookPublication? _publication;

        public int AddCount { get; private set; }
        public byte[]? Payload { get; set; }
        public OutboundWebhookPublication? Publication => _publication;

        public Task<OutboundWebhookPublication?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken) =>
            Task.FromResult(_publication?.Id == id ? _publication : null);

        public Task<OutboundWebhookPublication?> GetByIdempotencyKeyAsync(
            string ownerType,
            Guid ownerId,
            string idempotencyKey,
            CancellationToken cancellationToken) =>
            Task.FromResult(_publication is not null
                && _publication.OwnerType == ownerType
                && _publication.OwnerId == ownerId
                && _publication.IdempotencyKey == idempotencyKey
                    ? _publication
                    : null);

        public Task<byte[]?> GetCanonicalPayloadAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Payload);

        public Task<IReadOnlyList<OutboundWebhookPublication>> ListDueAsync(
            DateTimeOffset dueAt,
            int maximumCount,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<OutboundWebhookPublication>> ListAmbiguousDueAsync(
            DateTimeOffset dueAt,
            int maximumCount,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<OutboundWebhookPublication?> TryClaimAsync(
            Guid id,
            string claimOwner,
            DateTimeOffset claimedAt,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(
            OutboundWebhookPublication publication,
            ReadOnlyMemory<byte> canonicalPayload,
            CancellationToken cancellationToken)
        {
            _publication = publication;
            Payload = canonicalPayload.ToArray();
            AddCount++;
            return Task.CompletedTask;
        }
    }
}
