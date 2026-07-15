// ABOUTME: Verifies durable Svix publication processing, ambiguity reconciliation, and expired-claim recovery.
// ABOUTME: Proves provider calls occur outside transactions and never require a changed event identity.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Webhooks;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Webhooks;
using TUnit.Core;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class OutboundWebhookPublicationProcessorTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 15, 8, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task AmbiguousAcceptance_ReconcilesBeforeIdenticalRetryOutsideTransactions()
    {
        var fixture = new ProcessorFixture();
        fixture.Publisher.PublishResults.Enqueue(new(SvixPublishOutcome.Ambiguous, null, "transport_lost"));
        fixture.Publisher.ReconcileResults.Enqueue(new(SvixReconciliationOutcome.NotFound, null, null));
        fixture.Publisher.PublishResults.Enqueue(new(SvixPublishOutcome.Created, "msg_1", null));

        await fixture.Processor.ProcessDueAsync("worker-1", 10, CancellationToken.None);
        await Assert.That(fixture.Publication.Status).IsEqualTo(OutboundWebhookPublicationStatus.Ambiguous);

        fixture.Clock.Advance(TimeSpan.FromMinutes(1));
        await fixture.Processor.ProcessDueAsync("worker-1", 10, CancellationToken.None);

        await Assert.That(fixture.Publication.Status).IsEqualTo(OutboundWebhookPublicationStatus.Published);
        await Assert.That(fixture.Publisher.PublishRequests).Count().IsEqualTo(2);
        await Assert.That(fixture.Publisher.ReconcileRequests).Count().IsEqualTo(1);
        await Assert.That(fixture.Publisher.PublishRequests[0]).IsEqualTo(fixture.Publisher.PublishRequests[1]);
        await Assert.That(fixture.Publisher.CalledInsideTransaction).IsFalse();
    }

    [Test]
    public async Task ProviderCrash_LeavesLeaseForExpiryAndSameScopeCanRecover()
    {
        var fixture = new ProcessorFixture();
        fixture.Publisher.ThrowOnPublish = true;

        await Assert.That(async () =>
                await fixture.Processor.ProcessDueAsync("worker-1", 10, CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(fixture.Publication.Status).IsEqualTo(OutboundWebhookPublicationStatus.Claimed);

        fixture.Publisher.ThrowOnPublish = false;
        fixture.Publisher.PublishResults.Enqueue(new(SvixPublishOutcome.Created, "msg_2", null));
        fixture.Clock.Advance(TimeSpan.FromMinutes(2));
        await fixture.Processor.ProcessDueAsync("worker-2", 10, CancellationToken.None);

        await Assert.That(fixture.Publication.Status).IsEqualTo(OutboundWebhookPublicationStatus.Published);
        await Assert.That(fixture.Publication.AttemptCount).IsEqualTo(2);
    }

    private sealed class ProcessorFixture
    {
        public ProcessorFixture()
        {
            Publication = OutboundWebhookPublication.Create(
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                "client_onboarding_order",
                Guid.CreateVersion7(),
                Guid.CreateVersion7().ToString("D"),
                "client_onboarding.accepted",
                1,
                new string('a', 64),
                2,
                Now);
            Repository = new PublicationRepository(Publication, "{}"u8.ToArray());
            UnitOfWork = new TrackingUnitOfWork();
            Publisher = new RecordingPublisher(UnitOfWork);
            Clock = new MutableClock(Now);
            Processor = new OutboundWebhookPublicationProcessor(
                Repository,
                new ApplicationRepository(PartnerWebhookApplication.Create(
                    Guid.CreateVersion7(),
                    Publication.PartnerAccountId,
                    "app_1",
                    Now)),
                Publisher,
                UnitOfWork,
                new AuditWriter(),
                new UuidGenerator(),
                Clock);
        }

        public OutboundWebhookPublication Publication { get; }
        public PublicationRepository Repository { get; }
        public TrackingUnitOfWork UnitOfWork { get; }
        public RecordingPublisher Publisher { get; }
        public MutableClock Clock { get; }
        public OutboundWebhookPublicationProcessor Processor { get; }
    }

    private sealed class PublicationRepository(
        OutboundWebhookPublication publication,
        byte[] payload) : IOutboundWebhookPublicationRepository
    {
        public Task<OutboundWebhookPublication?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<OutboundWebhookPublication?>(publication.Id == id ? publication : null);

        public Task<OutboundWebhookPublication?> GetByIdempotencyKeyAsync(
            string ownerType,
            Guid ownerId,
            string idempotencyKey,
            CancellationToken cancellationToken) => Task.FromResult<OutboundWebhookPublication?>(publication);

        public Task<byte[]?> GetCanonicalPayloadAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<byte[]?>(publication.Id == id ? payload : null);

        public Task<IReadOnlyList<OutboundWebhookPublication>> ListDueAsync(
            DateTimeOffset dueAt,
            int maximumCount,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OutboundWebhookPublication>>(
                publication.Status == OutboundWebhookPublicationStatus.Pending
                    || publication.Status == OutboundWebhookPublicationStatus.Claimed
                        && publication.ClaimExpiresAt <= dueAt
                    || publication.Status == OutboundWebhookPublicationStatus.RetryScheduled
                        && publication.NextAttemptAt <= dueAt
                    ? [publication]
                    : []);

        public Task<IReadOnlyList<OutboundWebhookPublication>> ListAmbiguousDueAsync(
            DateTimeOffset dueAt,
            int maximumCount,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OutboundWebhookPublication>>(
                publication.Status == OutboundWebhookPublicationStatus.Ambiguous
                    && publication.NextAttemptAt <= dueAt
                    ? [publication]
                    : []);

        public Task<OutboundWebhookPublication?> TryClaimAsync(
            Guid id,
            string claimOwner,
            DateTimeOffset claimedAt,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken) =>
            Task.FromResult<OutboundWebhookPublication?>(
                publication.TryClaim(claimOwner, claimedAt, leaseDuration) ? publication : null);

        public Task AddAsync(
            OutboundWebhookPublication item,
            ReadOnlyMemory<byte> canonicalPayload,
            CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class ApplicationRepository(PartnerWebhookApplication application)
        : IPartnerWebhookApplicationRepository
    {
        public Task<PartnerWebhookApplication?> GetByPartnerAccountIdAsync(
            Guid partnerAccountId,
            CancellationToken cancellationToken) => Task.FromResult<PartnerWebhookApplication?>(application);

        public Task<PartnerWebhookApplication?> GetByProviderReferenceAsync(
            string providerApplicationReference,
            CancellationToken cancellationToken) => Task.FromResult<PartnerWebhookApplication?>(application);

        public Task AddAsync(PartnerWebhookApplication item, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class TrackingUnitOfWork : IUnitOfWork
    {
        public bool IsInTransaction { get; private set; }

        public async Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken)
        {
            IsInTransaction = true;
            try { await operation(cancellationToken); }
            finally { IsInTransaction = false; }
        }

        public async Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken)
        {
            IsInTransaction = true;
            try { return await operation(cancellationToken); }
            finally { IsInTransaction = false; }
        }
    }

    private sealed class RecordingPublisher(TrackingUnitOfWork unitOfWork) : ISvixMessagePublisher
    {
        public Queue<SvixPublishResult> PublishResults { get; } = new();
        public Queue<SvixReconciliationResult> ReconcileResults { get; } = new();
        public List<SvixPublishRequest> PublishRequests { get; } = [];
        public List<SvixReconcileRequest> ReconcileRequests { get; } = [];
        public bool CalledInsideTransaction { get; private set; }
        public bool ThrowOnPublish { get; set; }

        public Task<SvixPublishResult> PublishAsync(SvixPublishRequest request, CancellationToken cancellationToken)
        {
            CalledInsideTransaction |= unitOfWork.IsInTransaction;
            PublishRequests.Add(request);
            if (ThrowOnPublish) throw new InvalidOperationException("crash");
            return Task.FromResult(PublishResults.Dequeue());
        }

        public Task<SvixReconciliationResult> ReconcileAsync(
            SvixReconcileRequest request,
            CancellationToken cancellationToken)
        {
            CalledInsideTransaction |= unitOfWork.IsInTransaction;
            ReconcileRequests.Add(request);
            return Task.FromResult(ReconcileResults.Dequeue());
        }

        public Task<SvixApplicationResult> EnsureApplicationAsync(
            SvixEnsureApplicationRequest request,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<SvixPortalAccessResult> CreatePortalAccessAsync(
            SvixPortalAccessRequest request,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class MutableClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow { get; private set; } = utcNow;
        public void Advance(TimeSpan duration) => UtcNow = UtcNow.Add(duration);
    }

    private sealed class UuidGenerator : IUuidGenerator
    {
        public Guid New() => Guid.CreateVersion7();
    }

    private sealed class AuditWriter : IAuditWriter
    {
        public Task AppendAsync(AuditEntry auditEntry, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
