// ABOUTME: Verifies callback payload minimization, event deduplication, claims, retries, and dead letters.
// ABOUTME: Exercises the outbox-backed processor without network calls or plaintext signing-secret persistence.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Features.Onboarding;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Messaging;
using Event.ControlPlane.Domain.Onboarding;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class ClientOnboardingCallbackDeliveryTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 7, 12, 16, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task Subscription_RotationVersionsKeyAndRevocationIsTerminal()
    {
        var subscription = CallbackSubscription.Create(
            Id(3),
            Id(1),
            Id(2),
            new Uri("https://8.8.8.8/callback"),
            Id(4),
            $"callback:{Id(5):N}",
            Now);

        var previous = subscription.Rotate(
            Id(6),
            $"callback:{Id(7):N}",
            Now.AddMinutes(1));
        var revoked = subscription.Revoke(Now.AddMinutes(2));

        await Assert.That(previous).IsEqualTo($"callback:{Id(5):N}");
        await Assert.That(revoked).IsEqualTo($"callback:{Id(7):N}");
        await Assert.That(subscription.SigningKeyId).IsEqualTo(Id(6));
        await Assert.That(subscription.SigningKeyVersion).IsEqualTo(2);
        await Assert.That(subscription.Status).IsEqualTo(CallbackSubscriptionStatus.Revoked);
        await Assert.That(() => subscription.Rotate(
                Id(8),
                $"callback:{Id(9):N}",
                Now.AddMinutes(3)))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task Enqueue_DeduplicatesStableEventAndRedactsPayload()
    {
        var fixture = Fixture(delivered: true);

        var first = await fixture.Enqueuer.EnqueueAsync(
            fixture.Order,
            fixture.Order.Events[^1],
            CancellationToken.None);
        var replay = await fixture.Enqueuer.EnqueueAsync(
            fixture.Order,
            fixture.Order.Events[^1],
            CancellationToken.None);

        await Assert.That(first).IsEqualTo(replay);
        await Assert.That(fixture.Deliveries.Items.Count).IsEqualTo(1);
        await Assert.That(fixture.Outbox.Items.Count).IsEqualTo(1);
        var delivery = fixture.Deliveries.Items.Single();
        await Assert.That(delivery.EventType).IsEqualTo("client_onboarding.accepted");
        await Assert.That(delivery.Payload).Contains("\"schemaVersion\":1");
        await Assert.That(delivery.Payload).Contains("\"statusUrl\"");
        await Assert.That(delivery.Payload).DoesNotContain("erp-private-reference");
        await Assert.That(delivery.Payload).DoesNotContain("callback:");
        await Assert.That(delivery.Payload).DoesNotContain("profileHash");
        await Assert.That(delivery.Payload).DoesNotContain("externalReference");
    }

    [Test]
    public async Task Processor_DeliversOnceAndDoesNotBlindlyRepeatCompletedEvent()
    {
        var fixture = Fixture(delivered: true);
        await fixture.Enqueuer.EnqueueAsync(
            fixture.Order,
            fixture.Order.Events[^1],
            CancellationToken.None);

        var first = await fixture.Processor.ProcessDueAsync(
            "worker-one",
            10,
            CancellationToken.None);
        var second = await fixture.Processor.ProcessDueAsync(
            "worker-two",
            10,
            CancellationToken.None);

        await Assert.That(first).IsEqualTo(1);
        await Assert.That(second).IsEqualTo(0);
        await Assert.That(fixture.Sender.CallCount).IsEqualTo(1);
        await Assert.That(fixture.Deliveries.Items.Single().Status)
            .IsEqualTo(ClientOnboardingCallbackDeliveryStatus.Delivered);
        await Assert.That(fixture.Outbox.Items.Single().Status)
            .IsEqualTo(OutboxMessageStatus.Completed);
    }

    [Test]
    public async Task Processor_RetriesWithBackoffThenKeepsDeadLetterVisible()
    {
        var fixture = Fixture(delivered: false);
        await fixture.Enqueuer.EnqueueAsync(
            fixture.Order,
            fixture.Order.Events[^1],
            CancellationToken.None);

        for (var attempt = 0; attempt < ClientOnboardingCallbackEnqueuer.MaximumDeliveryAttempts; attempt++)
        {
            var processed = await fixture.Processor.ProcessDueAsync(
                "worker-one",
                10,
                CancellationToken.None);
            await Assert.That(processed).IsEqualTo(1);
            fixture.Clock.Advance(TimeSpan.FromMinutes(10));
        }

        var delivery = fixture.Deliveries.Items.Single();
        await Assert.That(fixture.Sender.CallCount)
            .IsEqualTo(ClientOnboardingCallbackEnqueuer.MaximumDeliveryAttempts);
        await Assert.That(delivery.Status)
            .IsEqualTo(ClientOnboardingCallbackDeliveryStatus.DeadLettered);
        await Assert.That(delivery.AttemptCount)
            .IsEqualTo(ClientOnboardingCallbackEnqueuer.MaximumDeliveryAttempts);
        await Assert.That(delivery.FailureCode).IsEqualTo("callback_http_transient");
        await Assert.That(delivery.DeadLetteredAt).IsNotNull();
        await Assert.That(fixture.Outbox.Items.Single().Status)
            .IsEqualTo(OutboxMessageStatus.DeadLettered);
    }

    [Test]
    public async Task Processor_CrashCyclesBeforeHttpDoNotConsumeAttemptsOrSplitDeadLetterState()
    {
        var fixture = Fixture(delivered: false);
        await fixture.Enqueuer.EnqueueAsync(
            fixture.Order,
            fixture.Order.Events[^1],
            CancellationToken.None);
        var delivery = fixture.Deliveries.Items.Single();
        var message = fixture.Outbox.Items.Single();

        for (var crash = 0; crash < 6; crash++)
        {
            var owner = $"crashed-worker-{crash}";
            await Assert.That(message.TryMarkAsProcessing(
                owner,
                fixture.Clock.UtcNow,
                ClientOnboardingCallbackDeliveryProcessor.ClaimLease)).IsTrue();
            await Assert.That(delivery.TryClaim(
                owner,
                fixture.Clock.UtcNow,
                ClientOnboardingCallbackDeliveryProcessor.ClaimLease)).IsTrue();
            fixture.Clock.Advance(ClientOnboardingCallbackDeliveryProcessor.ClaimLease);
        }

        await Assert.That(delivery.AttemptCount).IsEqualTo(0);
        await Assert.That(message.RetryCount).IsEqualTo(0);
        for (var attempt = 0; attempt < ClientOnboardingCallbackEnqueuer.MaximumDeliveryAttempts; attempt++)
        {
            await Assert.That(await fixture.Processor.ProcessDueAsync(
                "recovering-worker",
                10,
                CancellationToken.None)).IsEqualTo(1);
            fixture.Clock.Advance(TimeSpan.FromMinutes(10));
        }

        await Assert.That(fixture.Sender.CallCount)
            .IsEqualTo(ClientOnboardingCallbackEnqueuer.MaximumDeliveryAttempts);
        await Assert.That(delivery.AttemptCount)
            .IsEqualTo(ClientOnboardingCallbackEnqueuer.MaximumDeliveryAttempts);
        await Assert.That(delivery.Status)
            .IsEqualTo(ClientOnboardingCallbackDeliveryStatus.DeadLettered);
        await Assert.That(message.Status).IsEqualTo(OutboxMessageStatus.DeadLettered);
        var deadLetters = await fixture.Deliveries.ListByOrderAsync(
            delivery.PartnerAccountId,
            delivery.OnboardingOrderId,
            ClientOnboardingCallbackDeliveryStatus.DeadLettered,
            10,
            CancellationToken.None);
        await Assert.That(deadLetters).HasSingleItem();
    }

    [Test]
    public async Task Delivery_ExpiredClaimCanBeRecoveredOnlyByExactOwner()
    {
        var delivery = CreateDelivery();

        await Assert.That(delivery.TryClaim("worker-one", Now, TimeSpan.FromMinutes(1))).IsTrue();
        await Assert.That(delivery.TryClaim(
            "worker-two",
            Now.AddSeconds(59),
            TimeSpan.FromMinutes(1))).IsFalse();
        await Assert.That(delivery.TryClaim(
            "worker-two",
            Now.AddMinutes(1),
            TimeSpan.FromMinutes(1))).IsTrue();
        await Assert.That(delivery.TryBeginAttempt("worker-two", Now.AddMinutes(1))).IsTrue();
        await Assert.That(() => delivery.MarkDelivered(
            "worker-one",
            Id(7),
            1,
            Now.AddMinutes(1)))
            .Throws<InvalidOperationException>();

        delivery.MarkDelivered("worker-two", Id(7), 1, Now.AddMinutes(1));
        await Assert.That(delivery.Status)
            .IsEqualTo(ClientOnboardingCallbackDeliveryStatus.Delivered);
        await Assert.That(delivery.AttemptCount).IsEqualTo(1);
    }

    private static TestFixture Fixture(bool delivered)
    {
        var partnerId = Id(1);
        var customerId = Id(2);
        var subscription = CallbackSubscription.Create(
            Id(3),
            partnerId,
            customerId,
            new Uri("https://8.8.8.8/callback"),
            Id(4),
            $"callback:{Id(5):N}",
            Now);
        var order = ClientOnboardingOrder.Create(
            Id(6),
            partnerId,
            customerId,
            "erp",
            "erp-private-reference",
            ClientFulfillmentSelection.Create(
                ClientFulfillmentMode.DedicatedInstance,
                EventDeploymentMode.SingleTenant,
                InfrastructurePlacement.DedicatedServer,
                null),
            Id(7),
            new ClientOnboardingExecutionBinding(
                Id(20),
                new string('b', 64),
                new string('c', 64),
                new string('d', 64),
                Id(21),
                Id(22),
                1,
                new string('e', 64),
                new string('f', 64)),
            subscription.Id,
            new string('a', 64),
            "partner-machine",
            Now);
        order.AppendEvent(Id(8), ClientOnboardingOrderEventKind.Created, "partner-machine",
            "correlation-1", null, null, Now);
        order.MarkPreviewed(Now);
        order.AwaitApproval(Now);
        order.AppendEvent(Id(9), ClientOnboardingOrderEventKind.AwaitingApproval, "partner-machine",
            "correlation-1", null, null, Now);

        var subscriptions = new SubscriptionRepository(subscription);
        var deliveries = new DeliveryRepository();
        var outbox = new OutboxRepository();
        var clock = new MutableClock(Now);
        var sender = new RecordingSender(delivered);
        var audit = new AuditWriter();
        var uuid = new UuidGenerator();
        var enqueuer = new ClientOnboardingCallbackEnqueuer(
            subscriptions,
            deliveries,
            outbox,
            uuid);
        var processor = new ClientOnboardingCallbackDeliveryProcessor(
            deliveries,
            subscriptions,
            outbox,
            sender,
            new ImmediateUnitOfWork(),
            audit,
            uuid,
            clock);
        return new(order, enqueuer, processor, deliveries, outbox, sender, clock);
    }

    private static ClientOnboardingCallbackDelivery CreateDelivery()
    {
        const string payload = "{\"schemaVersion\":1}";
        var hash = Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(payload)))
            .ToLowerInvariant();
        return ClientOnboardingCallbackDelivery.Create(
            Id(10),
            Id(1),
            Id(2),
            Id(3),
            Id(6),
            Id(9),
            "client_onboarding.accepted",
            ClientOnboardingOrderState.AwaitingApproval,
            payload,
            hash,
            "correlation-1",
            Now,
            5);
    }

    private static Guid Id(int suffix) =>
        Guid.Parse($"01981112-0000-7000-8000-{suffix:D12}");

    private sealed record TestFixture(
        ClientOnboardingOrder Order,
        ClientOnboardingCallbackEnqueuer Enqueuer,
        ClientOnboardingCallbackDeliveryProcessor Processor,
        DeliveryRepository Deliveries,
        OutboxRepository Outbox,
        RecordingSender Sender,
        MutableClock Clock);

    private sealed class SubscriptionRepository(params CallbackSubscription[] subscriptions)
        : ICallbackSubscriptionRepository
    {
        private readonly List<CallbackSubscription> _items = [.. subscriptions];

        public Task<CallbackSubscription?> GetAsync(
            Guid partnerAccountId,
            Guid subscriptionId,
            CancellationToken cancellationToken) =>
            Task.FromResult(_items.SingleOrDefault(item =>
                item.PartnerAccountId == partnerAccountId && item.Id == subscriptionId));

        public Task<IReadOnlyList<CallbackSubscription>> ListAsync(
            Guid partnerAccountId,
            Guid customerAccountId,
            int maximumCount,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<CallbackSubscription>>(_items
                .Where(item => item.PartnerAccountId == partnerAccountId
                    && item.CustomerAccountId == customerAccountId)
                .Take(maximumCount)
                .ToArray());

        public Task AddAsync(
            CallbackSubscription subscription,
            CancellationToken cancellationToken)
        {
            _items.Add(subscription);
            return Task.CompletedTask;
        }
    }

    private sealed class DeliveryRepository : IClientOnboardingCallbackDeliveryRepository
    {
        public List<ClientOnboardingCallbackDelivery> Items { get; } = [];

        public Task<ClientOnboardingCallbackDelivery?> GetAsync(
            Guid partnerAccountId,
            Guid deliveryId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Items.SingleOrDefault(item =>
                item.PartnerAccountId == partnerAccountId && item.Id == deliveryId));

        public Task<ClientOnboardingCallbackDelivery?> GetByEventIdAsync(
            Guid eventId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Items.SingleOrDefault(item => item.EventId == eventId));

        public Task<IReadOnlyList<ClientOnboardingCallbackDelivery>> ListByOrderAsync(
            Guid partnerAccountId,
            Guid onboardingOrderId,
            ClientOnboardingCallbackDeliveryStatus? status,
            int maximumCount,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ClientOnboardingCallbackDelivery>>(Items
                .Where(item => item.PartnerAccountId == partnerAccountId
                    && item.OnboardingOrderId == onboardingOrderId
                    && (status is null || item.Status == status))
                .Take(maximumCount)
                .ToArray());

        public Task<IReadOnlyList<ClientOnboardingCallbackDelivery>> ListDueAsync(
            DateTimeOffset dueAt,
            int maximumCount,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ClientOnboardingCallbackDelivery>>(Items
                .Where(item => item.Status == ClientOnboardingCallbackDeliveryStatus.Pending
                    || item.Status == ClientOnboardingCallbackDeliveryStatus.Failed
                        && item.NextAttemptAt <= dueAt
                    || item.Status == ClientOnboardingCallbackDeliveryStatus.Processing
                        && item.ClaimExpiresAt <= dueAt)
                .Take(maximumCount)
                .ToArray());

        public Task<ClientOnboardingCallbackDelivery?> TryClaimAsync(
            Guid id,
            string claimOwner,
            DateTimeOffset claimedAt,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken)
        {
            var delivery = Items.SingleOrDefault(item => item.Id == id);
            return Task.FromResult(delivery is not null
                && delivery.TryClaim(claimOwner, claimedAt, leaseDuration)
                    ? delivery
                    : null);
        }

        public Task AddAsync(
            ClientOnboardingCallbackDelivery delivery,
            CancellationToken cancellationToken)
        {
            Items.Add(delivery);
            return Task.CompletedTask;
        }
    }

    private sealed class OutboxRepository : IOutboxRepository
    {
        public List<OutboxMessage> Items { get; } = [];

        public Task<OutboxMessage?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Items.SingleOrDefault(item => item.Id == id));

        public Task<IReadOnlyList<OutboxMessage>> ListDueAsync(
            DateTimeOffset dueAt,
            int maximumCount,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OutboxMessage>>(Items
                .Where(item => item.Status == OutboxMessageStatus.Pending
                    || item.Status == OutboxMessageStatus.Failed && item.NextRetryAt <= dueAt
                    || item.Status == OutboxMessageStatus.Processing && item.ClaimExpiresAt <= dueAt)
                .Take(maximumCount)
                .ToArray());

        public Task<OutboxMessage?> TryMarkAsProcessingAsync(
            Guid id,
            string claimOwner,
            DateTimeOffset processingAt,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken)
        {
            var message = Items.SingleOrDefault(item => item.Id == id);
            return Task.FromResult(message is not null
                && message.TryMarkAsProcessing(claimOwner, processingAt, leaseDuration)
                    ? message
                    : null);
        }

        public Task<bool> MarkCompletedAsync(
            Guid id,
            string claimOwner,
            DateTimeOffset completedAt,
            CancellationToken cancellationToken)
        {
            var message = Items.SingleOrDefault(item => item.Id == id);
            message?.MarkCompleted(claimOwner, completedAt);
            return Task.FromResult(message is not null);
        }

        public Task<bool> MarkFailedAsync(
            Guid id,
            string claimOwner,
            string redactedError,
            DateTimeOffset failedAt,
            int initialRetryDelaySeconds,
            int maxRetryDelaySeconds,
            CancellationToken cancellationToken)
        {
            var message = Items.SingleOrDefault(item => item.Id == id);
            message?.MarkFailed(
                claimOwner,
                redactedError,
                failedAt,
                initialRetryDelaySeconds,
                maxRetryDelaySeconds);
            return Task.FromResult(message is not null);
        }

        public Task<bool> MarkDeadLetteredAsync(
            Guid id,
            string claimOwner,
            string redactedError,
            DateTimeOffset deadLetteredAt,
            CancellationToken cancellationToken)
        {
            var message = Items.SingleOrDefault(item => item.Id == id);
            message?.MarkDeadLettered(claimOwner, redactedError, deadLetteredAt);
            return Task.FromResult(message is not null);
        }

        public Task AddAsync(OutboxMessage message, CancellationToken cancellationToken)
        {
            Items.Add(message);
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingSender(bool delivered) : IClientOnboardingCallbackSender
    {
        public int CallCount { get; private set; }

        public Task<CallbackSendResult> SendAsync(
            CallbackSubscription subscription,
            ClientOnboardingCallbackDelivery delivery,
            CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(delivered
                ? new CallbackSendResult(
                    true,
                    false,
                    null,
                    subscription.SigningKeyId,
                    subscription.SigningKeyVersion)
                : new CallbackSendResult(
                    false,
                    false,
                    "callback_http_transient",
                    subscription.SigningKeyId,
                    subscription.SigningKeyVersion));
        }
    }

    private sealed class ImmediateUnitOfWork : IUnitOfWork
    {
        public Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken) => operation(cancellationToken);

        public Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken) => operation(cancellationToken);
    }

    private sealed class AuditWriter : IAuditWriter
    {
        public Task AppendAsync(AuditEntry auditEntry, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class MutableClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow { get; private set; } = now;

        public void Advance(TimeSpan duration) => UtcNow = UtcNow.Add(duration);
    }

    private sealed class UuidGenerator : IUuidGenerator
    {
        public Guid New() => Guid.CreateVersion7();
    }
}
