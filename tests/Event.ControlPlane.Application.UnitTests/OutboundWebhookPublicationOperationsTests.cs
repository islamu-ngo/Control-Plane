// ABOUTME: Verifies transactional operator retry and resolution behavior for outbound webhook publications.
// ABOUTME: Locks retained-payload, immutable identity, attributed audit, and concurrency-conflict outcomes.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Webhooks;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Webhooks;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class OutboundWebhookPublicationOperationsTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 7, 19, 15, 0, 0, TimeSpan.Zero);
    private static readonly Guid PublicationId =
        Guid.Parse("01980b25-6400-7000-8000-000000000641");
    private static readonly Guid PartnerId =
        Guid.Parse("01980b25-6400-7000-8000-000000000642");
    private static readonly Guid CustomerId =
        Guid.Parse("01980b25-6400-7000-8000-000000000643");
    private static readonly Guid OperatorId =
        Guid.Parse("01980b25-6400-7000-8000-000000000644");

    [Test]
    public async Task Retry_RetainedDeadLetterPreservesIdentityAndWritesAttributedAudit()
    {
        var publication = DeadLetteredPublication(withProviderApplication: true);
        var repository = new PublicationRepository(publication, [1, 2, 3]);
        var audit = new RecordingAuditWriter();
        var handler = Handler(repository, audit, new ImmediateUnitOfWork());

        var result = await handler.Handle(
            new RetryOutboundWebhookPublicationCommand(PublicationId),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value!.Status).IsEqualTo(OutboundWebhookPublicationStatus.Ambiguous);
        await Assert.That(result.Value.Id).IsEqualTo(PublicationId);
        await Assert.That(result.Value.PayloadHash).IsEqualTo(new string('b', 64));
        await Assert.That(publication.ProviderApplicationReference).IsEqualTo("app_opaque");
        await Assert.That(audit.Entries).Count().IsEqualTo(1);
        await Assert.That(audit.Entries[0].Action).IsEqualTo("outbound-webhook.retry-requested");
        await Assert.That(audit.Entries[0].Metadata["customerAccountId"])
            .IsEqualTo(CustomerId.ToString("D"));
        await Assert.That(audit.Entries[0].Metadata.Keys).DoesNotContain("payload");
    }

    [Test]
    public async Task Retry_PurgedPayloadFailsBeforeChangingPublication()
    {
        var publication = DeadLetteredPublication(withProviderApplication: true);
        publication.Resolve(OperatorId, "Reviewed and closed.", Now.AddMinutes(2));
        publication.TryMarkPayloadPurged(Now.AddDays(31), TimeSpan.FromDays(30));
        var repository = new PublicationRepository(publication, null);
        var audit = new RecordingAuditWriter();
        var handler = Handler(repository, audit, new ImmediateUnitOfWork());

        var result = await handler.Handle(
            new RetryOutboundWebhookPublicationCommand(PublicationId),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("webhook_payload_purged");
        await Assert.That(publication.Status).IsEqualTo(OutboundWebhookPublicationStatus.DeadLettered);
        await Assert.That(audit.Entries).IsEmpty();
    }

    [Test]
    public async Task Resolve_ConcurrentWinnerReturnsStableConflictWithoutAudit()
    {
        var publication = DeadLetteredPublication(withProviderApplication: false);
        var repository = new PublicationRepository(publication, [1]);
        var audit = new RecordingAuditWriter();
        var handler = Handler(repository, audit, new ConcurrencyLosingUnitOfWork());

        var result = await handler.Handle(
            new ResolveOutboundWebhookPublicationCommand(PublicationId, "Reviewed and closed."),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("webhook_publication_changed");
        await Assert.That(audit.Entries).IsEmpty();
    }

    [Test]
    public async Task Resolve_RecordsActorReasonAndRedactedAttributedAudit()
    {
        var publication = DeadLetteredPublication(withProviderApplication: false);
        var repository = new PublicationRepository(publication, [1]);
        var audit = new RecordingAuditWriter();
        var handler = Handler(repository, audit, new ImmediateUnitOfWork());

        var result = await handler.Handle(
            new ResolveOutboundWebhookPublicationCommand(PublicationId, "  Reviewed and closed.  "),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(publication.ResolvedByOperatorAccountId).IsEqualTo(OperatorId);
        await Assert.That(publication.ResolutionReason).IsEqualTo("Reviewed and closed.");
        await Assert.That(audit.Entries).Count().IsEqualTo(1);
        await Assert.That(audit.Entries[0].Metadata["customerAccountId"])
            .IsEqualTo(CustomerId.ToString("D"));
        await Assert.That(audit.Entries[0].Metadata.Keys).DoesNotContain("reason");
    }

    [Test]
    public async Task Retry_ConcurrentWinnerReturnsStableConflictWithoutAudit()
    {
        var publication = DeadLetteredPublication(withProviderApplication: true);
        var repository = new PublicationRepository(publication, [1]);
        var audit = new RecordingAuditWriter();
        var handler = Handler(repository, audit, new ConcurrencyLosingUnitOfWork());

        var result = await handler.Handle(
            new RetryOutboundWebhookPublicationCommand(PublicationId),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("webhook_publication_changed");
        await Assert.That(audit.Entries).IsEmpty();
    }

    [Test]
    public async Task List_RejectsPageWhoseOffsetExceedsTheBoundedPersistenceRange()
    {
        var handler = new OutboundWebhookPublicationQueryHandler(
            new PartnerRepository(PartnerAccount.Create(PartnerId, "ISLAMU", Now.AddHours(-1))),
            new PublicationRepository(DeadLetteredPublication(withProviderApplication: false), [1]));

        var result = await handler.Handle(
            new ListOutboundWebhookPublicationsQuery(int.MaxValue, PageRequest.MaximumPageSize),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("page_invalid");
    }

    private static OutboundWebhookPublicationCommandHandler Handler(
        PublicationRepository publications,
        RecordingAuditWriter audit,
        IUnitOfWork unitOfWork) =>
        new(
            new HumanActor(),
            new RequestContext(),
            new PartnerRepository(PartnerAccount.Create(PartnerId, "ISLAMU", Now.AddHours(-1))),
            publications,
            unitOfWork,
            audit,
            new UuidGenerator(),
            new Clock());

    private static OutboundWebhookPublication DeadLetteredPublication(bool withProviderApplication)
    {
        var publication = OutboundWebhookPublication.Create(
            PublicationId,
            PartnerId,
            CustomerId,
            "customer",
            CustomerId,
            "deployment-failed:1",
            "deployment.failed",
            1,
            new string('b', 64),
            3,
            "correlation-operations",
            null,
            Now.AddHours(-1));
        publication.TryClaim("worker", Now, TimeSpan.FromMinutes(1));
        publication.BeginAttempt("worker", Now);
        if (withProviderApplication)
        {
            publication.MarkPublishAcceptancePending(
                "worker",
                "app_opaque",
                Now,
                Now.AddHours(12));
        }

        publication.MarkDeadLettered("worker", "svix-attempts-exhausted", Now.AddMinutes(1));
        return publication;
    }

    private sealed class PublicationRepository(
        OutboundWebhookPublication publication,
        byte[]? payload) : IOutboundWebhookPublicationRepository
    {
        public Task<OutboundWebhookPublication?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(id == publication.Id ? publication : null);

        public Task<OutboundWebhookPublication?> GetByIdempotencyKeyAsync(
            string ownerType,
            Guid ownerId,
            string idempotencyKey,
            CancellationToken cancellationToken) =>
            Task.FromResult<OutboundWebhookPublication?>(null);

        public Task<byte[]?> GetCanonicalPayloadAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(id == publication.Id ? payload : null);

        public Task<IReadOnlyList<OutboundWebhookPublication>> ListDueAsync(
            DateTimeOffset dueAt,
            int maximumCount,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OutboundWebhookPublication>>([]);

        public Task<IReadOnlyList<OutboundWebhookPublication>> ListAmbiguousDueAsync(
            DateTimeOffset dueAt,
            int maximumCount,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OutboundWebhookPublication>>([]);

        public Task<OutboundWebhookPublication?> TryClaimAsync(
            Guid id,
            string claimOwner,
            DateTimeOffset claimedAt,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken) =>
            Task.FromResult<OutboundWebhookPublication?>(null);

        public Task AddAsync(
            OutboundWebhookPublication added,
            ReadOnlyMemory<byte> canonicalPayload,
            CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class PartnerRepository(PartnerAccount partner) : IPartnerAccountRepository
    {
        public Task AcquireCapacityLockAsync(Guid partnerAccountId, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<PartnerAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(id == partner.Id ? partner : null);

        public Task<PartnerAccount?> GetActiveAsync(CancellationToken cancellationToken) =>
            Task.FromResult<PartnerAccount?>(partner);

        public Task AddAsync(PartnerAccount partnerAccount, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class RecordingAuditWriter : IAuditWriter
    {
        public List<AuditEntry> Entries { get; } = [];

        public Task AppendAsync(AuditEntry auditEntry, CancellationToken cancellationToken)
        {
            Entries.Add(auditEntry);
            return Task.CompletedTask;
        }
    }

    private sealed class ImmediateUnitOfWork : IUnitOfWork
    {
        public async Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken) => await operation(cancellationToken);

        public Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken) => operation(cancellationToken);
    }

    private sealed class ConcurrencyLosingUnitOfWork : IUnitOfWork
    {
        public Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken) =>
            throw new UnitOfWorkConcurrencyException(new InvalidOperationException("concurrent winner"));

        public Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken) =>
            throw new UnitOfWorkConcurrencyException(new InvalidOperationException("concurrent winner"));
    }

    private sealed class HumanActor : ICurrentActor
    {
        public bool IsAuthenticated => true;
        public CurrentActorKind Kind => CurrentActorKind.HumanOperator;
        public string Subject => "operator-subject";
        public Guid? PartnerAccountId => PartnerId;
        public IReadOnlySet<string> Roles => new HashSet<string> { "administrator" };
        public IReadOnlySet<string> Scopes => new HashSet<string>();
        public Guid? SupportGrantId => null;
        public Guid? OperatorAccountId => OperatorId;
        public OperatorAccountStatus? OperatorStatus => OperatorAccountStatus.Active;
    }

    private sealed class RequestContext : IRequestContext
    {
        public string CorrelationId => "correlation-123";
    }

    private sealed class UuidGenerator : IUuidGenerator
    {
        public Guid New() => Guid.CreateVersion7();
    }

    private sealed class Clock : IClock
    {
        public DateTimeOffset UtcNow => Now.AddMinutes(3);
    }
}
