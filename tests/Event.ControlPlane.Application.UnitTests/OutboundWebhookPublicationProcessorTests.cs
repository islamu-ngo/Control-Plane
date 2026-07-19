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
    public async Task Conflict_ReconcilesBeforeAnyFurtherPublish()
    {
        var fixture = new ProcessorFixture();
        fixture.Publisher.PublishResults.Enqueue(new(SvixPublishOutcome.AlreadyCreated, null, null));

        await fixture.Processor.ProcessDueAsync("worker-1", 10, CancellationToken.None);
        await Assert.That(fixture.Publication.Status).IsEqualTo(OutboundWebhookPublicationStatus.Ambiguous);

        fixture.Publisher.ReconcileResults.Enqueue(
            new(SvixReconciliationOutcome.Found, "msg_existing", null));
        fixture.Clock.Advance(TimeSpan.FromMinutes(1));
        await fixture.Processor.ProcessDueAsync("worker-2", 10, CancellationToken.None);

        await Assert.That(fixture.Publication.Status).IsEqualTo(OutboundWebhookPublicationStatus.Published);
        await Assert.That(fixture.Publisher.PublishRequests).Count().IsEqualTo(1);
        await Assert.That(fixture.Publisher.ReconcileRequests).Count().IsEqualTo(1);
    }

    [Test]
    public async Task AcceptedThenKilled_PersistsMarkerAndReconcilesWithoutRepublishing()
    {
        var fixture = new ProcessorFixture();
        fixture.Publisher.ThrowAfterAcceptance = true;

        await Assert.That(async () =>
                await fixture.Processor.ProcessDueAsync("worker-1", 10, CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(fixture.Publication.Status).IsEqualTo(OutboundWebhookPublicationStatus.Claimed);
        await Assert.That(fixture.Publication.AmbiguousSinceAt).IsEqualTo(Now);
        await Assert.That(fixture.Publication.ReconcileUntil)
            .IsEqualTo(SvixAmbiguousAcceptanceContract.GetReconcileUntil(Now));
        await Assert.That(fixture.Publisher.MarkerWasCommittedBeforePublish).IsTrue();

        fixture.Publisher.ThrowAfterAcceptance = false;
        fixture.Publisher.ReconcileResults.Enqueue(new(SvixReconciliationOutcome.Found, "msg_2", null));
        fixture.Clock.Advance(TimeSpan.FromMinutes(2));
        await fixture.Processor.ProcessDueAsync("worker-2", 10, CancellationToken.None);

        await Assert.That(fixture.Publication.Status).IsEqualTo(OutboundWebhookPublicationStatus.Published);
        await Assert.That(fixture.Publication.AttemptCount).IsEqualTo(2);
        await Assert.That(fixture.Publisher.PublishRequests).Count().IsEqualTo(1);
        await Assert.That(fixture.Publisher.ReconcileRequests).Count().IsEqualTo(1);
        await Assert.That(fixture.Publication.EventId).IsEqualTo(fixture.Publisher.PublishRequests[0].EventId);
        await Assert.That(fixture.Publication.IdempotencyKey)
            .IsEqualTo(fixture.Publisher.PublishRequests[0].IdempotencyKey);
        await Assert.That(fixture.Publisher.PublishRequests[0].Payload.ToArray())
            .IsEquivalentTo("{}"u8.ToArray());
    }

    [Test]
    public async Task ReclaimedPublication_FencesLateOwnerSettlement()
    {
        var fixture = new ProcessorFixture();
        var accepted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<SvixPublishResult>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Publisher.PublishOverride = (_, _) =>
        {
            accepted.TrySetResult();
            return release.Task;
        };

        Task firstOwner = fixture.Processor.ProcessDueAsync("worker-1", 10, CancellationToken.None);
        await accepted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        fixture.Clock.Advance(TimeSpan.FromMinutes(2));
        fixture.Publisher.ReconcileResults.Enqueue(
            new(SvixReconciliationOutcome.Found, "msg_reclaimed", null));

        await fixture.Processor.ProcessDueAsync("worker-2", 10, CancellationToken.None);
        release.SetResult(new(SvixPublishOutcome.Created, "msg_late", null));

        await Assert.That(async () => await firstOwner).Throws<InvalidOperationException>();
        await Assert.That(fixture.Publication.Status).IsEqualTo(OutboundWebhookPublicationStatus.Published);
        await Assert.That(fixture.Publication.ProviderMessageReference).IsEqualTo("msg_reclaimed");
        await Assert.That(fixture.AuditWriter.Entries).Count().IsEqualTo(1);
    }

    [Test]
    public async Task CallerCancellationAfterAcceptance_LeavesMarkerForReconciliation()
    {
        var fixture = new ProcessorFixture();
        using var cancellation = new CancellationTokenSource();
        fixture.Publisher.PublishOverride = (_, token) =>
        {
            cancellation.Cancel();
            return Task.FromCanceled<SvixPublishResult>(token);
        };

        await Assert.That(async () =>
                await fixture.Processor.ProcessDueAsync("worker-1", 10, cancellation.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(fixture.Publication.Status).IsEqualTo(OutboundWebhookPublicationStatus.Claimed);
        await Assert.That(fixture.Publication.AmbiguousSinceAt).IsEqualTo(Now);

        fixture.Publisher.PublishOverride = null;
        fixture.Publisher.ReconcileResults.Enqueue(
            new(SvixReconciliationOutcome.Found, "msg_cancelled", null));
        fixture.Clock.Advance(TimeSpan.FromMinutes(2));
        await fixture.Processor.ProcessDueAsync("worker-2", 10, CancellationToken.None);

        await Assert.That(fixture.Publication.Status).IsEqualTo(OutboundWebhookPublicationStatus.Published);
        await Assert.That(fixture.Publisher.PublishRequests).Count().IsEqualTo(1);
    }

    [Test]
    public async Task RepeatedInterruption_AlwaysReturnsToLookupWithoutRepublishing()
    {
        var fixture = new ProcessorFixture();
        fixture.Publisher.ThrowAfterAcceptance = true;
        await Assert.That(async () =>
                await fixture.Processor.ProcessDueAsync("worker-1", 10, CancellationToken.None))
            .Throws<InvalidOperationException>();

        fixture.Publisher.ThrowAfterAcceptance = false;
        fixture.Publisher.ThrowOnReconcile = true;
        fixture.Clock.Advance(TimeSpan.FromMinutes(2));
        await Assert.That(async () =>
                await fixture.Processor.ProcessDueAsync("worker-2", 10, CancellationToken.None))
            .Throws<InvalidOperationException>();

        fixture.Publisher.ThrowOnReconcile = false;
        fixture.Publisher.ReconcileResults.Enqueue(
            new(SvixReconciliationOutcome.Found, "msg_after_interruptions", null));
        fixture.Clock.Advance(TimeSpan.FromMinutes(2));
        await fixture.Processor.ProcessDueAsync("worker-3", 10, CancellationToken.None);

        await Assert.That(fixture.Publication.Status).IsEqualTo(OutboundWebhookPublicationStatus.Published);
        await Assert.That(fixture.Publisher.PublishRequests).Count().IsEqualTo(1);
        await Assert.That(fixture.Publisher.ReconcileRequests).Count().IsEqualTo(2);
    }

    [Test]
    public async Task TransactionRetry_ReloadsFreshPublicationBeforeMutationAndAudit()
    {
        var fixture = new ProcessorFixture();
        var retryPublication = OutboundWebhookPublication.Create(
            fixture.Publication.Id,
            fixture.Publication.PartnerAccountId,
            fixture.Publication.CustomerAccountId,
            fixture.Publication.OwnerType,
            fixture.Publication.OwnerId,
            fixture.Publication.IdempotencyKey,
            fixture.Publication.EventType,
            fixture.Publication.SchemaVersion,
            fixture.Publication.PayloadHash,
            fixture.Publication.PayloadLength,
            fixture.Publication.OccurredAt);
        retryPublication.TryClaim("worker-1", Now, OutboundWebhookPublicationProcessor.ClaimLease);
        retryPublication.BeginAttempt("worker-1", Now);
        fixture.UnitOfWork.RetryTransaction = 2;
        fixture.UnitOfWork.BeforeRetry = () =>
        {
            fixture.Repository.Replace(retryPublication);
            fixture.AuditWriter.Entries.Clear();
        };
        fixture.Publisher.PublishResults.Enqueue(new(SvixPublishOutcome.Created, "msg_retry", null));

        await fixture.Processor.ProcessDueAsync("worker-1", 10, CancellationToken.None);

        await Assert.That(fixture.Repository.Current).IsSameReferenceAs(retryPublication);
        await Assert.That(fixture.Repository.GetByIdCallCount).IsEqualTo(3);
        await Assert.That(retryPublication.Status).IsEqualTo(OutboundWebhookPublicationStatus.Published);
        await Assert.That(retryPublication.ProviderMessageReference).IsEqualTo("msg_retry");
        await Assert.That(fixture.AuditWriter.Entries).Count().IsEqualTo(1);
        await Assert.That(fixture.AuditWriter.Entries[0].Metadata["status"]).IsEqualTo("Published");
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
            AuditWriter = new AuditWriter();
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
                AuditWriter,
                new UuidGenerator(),
                Clock);
        }

        public OutboundWebhookPublication Publication { get; }
        public PublicationRepository Repository { get; }
        public TrackingUnitOfWork UnitOfWork { get; }
        public RecordingPublisher Publisher { get; }
        public AuditWriter AuditWriter { get; }
        public MutableClock Clock { get; }
        public OutboundWebhookPublicationProcessor Processor { get; }
    }

    private sealed class PublicationRepository(
        OutboundWebhookPublication publication,
        byte[] payload) : IOutboundWebhookPublicationRepository
    {
        public OutboundWebhookPublication Current { get; private set; } = publication;
        public int GetByIdCallCount { get; private set; }

        public Task<OutboundWebhookPublication?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        {
            GetByIdCallCount++;
            return Task.FromResult<OutboundWebhookPublication?>(Current.Id == id ? Current : null);
        }

        public Task<OutboundWebhookPublication?> GetByIdempotencyKeyAsync(
            string ownerType,
            Guid ownerId,
            string idempotencyKey,
            CancellationToken cancellationToken) => Task.FromResult<OutboundWebhookPublication?>(Current);

        public Task<byte[]?> GetCanonicalPayloadAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<byte[]?>(Current.Id == id ? payload : null);

        public Task<IReadOnlyList<OutboundWebhookPublication>> ListDueAsync(
            DateTimeOffset dueAt,
            int maximumCount,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OutboundWebhookPublication>>(
                Current.Status == OutboundWebhookPublicationStatus.Pending
                    || Current.Status == OutboundWebhookPublicationStatus.Claimed
                        && Current.ClaimExpiresAt <= dueAt
                    || Current.Status == OutboundWebhookPublicationStatus.RetryScheduled
                        && Current.NextAttemptAt <= dueAt
                    ? [Current]
                    : []);

        public Task<IReadOnlyList<OutboundWebhookPublication>> ListAmbiguousDueAsync(
            DateTimeOffset dueAt,
            int maximumCount,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OutboundWebhookPublication>>(
                Current.Status == OutboundWebhookPublicationStatus.Ambiguous
                    && Current.NextAttemptAt <= dueAt
                    ? [Current]
                    : []);

        public Task<OutboundWebhookPublication?> TryClaimAsync(
            Guid id,
            string claimOwner,
            DateTimeOffset claimedAt,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken) =>
            Task.FromResult<OutboundWebhookPublication?>(
                Current.TryClaim(claimOwner, claimedAt, leaseDuration) ? Current : null);

        public Task AddAsync(
            OutboundWebhookPublication item,
            ReadOnlyMemory<byte> canonicalPayload,
            CancellationToken cancellationToken) => Task.CompletedTask;

        public void Replace(OutboundWebhookPublication replacement) => Current = replacement;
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
        private int _transactionCount;

        public bool IsInTransaction { get; private set; }
        public int CompletedTransactions { get; private set; }
        public int RetryTransaction { get; set; }
        public Action? BeforeRetry { get; set; }

        public async Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken)
        {
            var transaction = ++_transactionCount;
            IsInTransaction = true;
            try
            {
                await operation(cancellationToken);
                if (transaction == RetryTransaction)
                {
                    BeforeRetry?.Invoke();
                    await operation(cancellationToken);
                }
            }
            finally
            {
                IsInTransaction = false;
                CompletedTransactions++;
            }
        }

        public async Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken)
        {
            var transaction = ++_transactionCount;
            IsInTransaction = true;
            try
            {
                var result = await operation(cancellationToken);
                if (transaction == RetryTransaction)
                {
                    BeforeRetry?.Invoke();
                    result = await operation(cancellationToken);
                }

                return result;
            }
            finally
            {
                IsInTransaction = false;
                CompletedTransactions++;
            }
        }
    }

    private sealed class RecordingPublisher(TrackingUnitOfWork unitOfWork) : ISvixMessagePublisher
    {
        public Queue<SvixPublishResult> PublishResults { get; } = new();
        public Queue<SvixReconciliationResult> ReconcileResults { get; } = new();
        public List<SvixPublishRequest> PublishRequests { get; } = [];
        public List<SvixReconcileRequest> ReconcileRequests { get; } = [];
        public bool CalledInsideTransaction { get; private set; }
        public bool ThrowAfterAcceptance { get; set; }
        public bool ThrowOnReconcile { get; set; }
        public bool MarkerWasCommittedBeforePublish { get; private set; }
        public Func<SvixPublishRequest, CancellationToken, Task<SvixPublishResult>>? PublishOverride { get; set; }

        public Task<SvixPublishResult> PublishAsync(SvixPublishRequest request, CancellationToken cancellationToken)
        {
            CalledInsideTransaction |= unitOfWork.IsInTransaction;
            PublishRequests.Add(request);
            MarkerWasCommittedBeforePublish |= !unitOfWork.IsInTransaction
                && unitOfWork.CompletedTransactions > 0;
            if (ThrowAfterAcceptance) throw new InvalidOperationException("accepted-then-killed");
            if (PublishOverride is not null) return PublishOverride(request, cancellationToken);
            return Task.FromResult(PublishResults.Dequeue());
        }

        public Task<SvixReconciliationResult> ReconcileAsync(
            SvixReconcileRequest request,
            CancellationToken cancellationToken)
        {
            CalledInsideTransaction |= unitOfWork.IsInTransaction;
            ReconcileRequests.Add(request);
            if (ThrowOnReconcile) throw new InvalidOperationException("reconcile-interrupted");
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
        public List<AuditEntry> Entries { get; } = [];

        public Task AppendAsync(AuditEntry auditEntry, CancellationToken cancellationToken)
        {
            Entries.Add(auditEntry);
            return Task.CompletedTask;
        }
    }
}
