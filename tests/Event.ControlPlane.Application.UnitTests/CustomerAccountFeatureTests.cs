// ABOUTME: Verifies customer reads cannot cross the active partner ownership boundary.
// ABOUTME: Uses in-memory repository ports to keep the security check isolated from PostgreSQL.

using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Customers;
using Event.ControlPlane.Application.Features.Fleet;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Messaging;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class CustomerAccountFeatureTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 7, 11, 21, 0, 0, TimeSpan.Zero);
    private static readonly Guid ActivePartnerId =
        Guid.Parse("01980b17-fc00-7000-8000-000000000001");
    private static readonly Guid OtherPartnerId =
        Guid.Parse("01980b17-fc00-7000-8000-000000000002");
    private static readonly Guid CustomerId =
        Guid.Parse("01980b17-fc00-7000-8000-000000000003");

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [Category("CustomerMutationIdempotency")]
    public async Task CreateCustomer_DistinctNewlineFieldsConflictButIdenticalRetryReplays(bool machine)
    {
        var fixture = CreateMutationFixture();
        Task<CommandResult<CustomerAccountView>> CreateAsync(string name, string reference) => machine
            ? fixture.Machine.Handle(new CreatePartnerCustomerAccountCommand(
                name, reference, null, "same-key"), CancellationToken.None)
            : fixture.Human.Handle(new CreateCustomerAccountCommand(
                name, reference, null, "same-key"), CancellationToken.None);

        var first = await CreateAsync("Alpha\nBeta", "Gamma");
        var replay = await CreateAsync(" Alpha\nBeta ", " Gamma ");
        var conflict = await CreateAsync("Alpha", "Beta\nGamma");

        await Assert.That(first.IsSuccess).IsTrue();
        await Assert.That(replay.Value!.Id).IsEqualTo(first.Value!.Id);
        await Assert.That(conflict.IsSuccess).IsFalse();
        await Assert.That(conflict.Error!.Code).IsEqualTo("idempotency_key_conflict");
        await Assert.That(fixture.Customers.Count).IsEqualTo(1);
        await Assert.That(fixture.Audits.Entries).HasSingleItem();
        await Assert.That(fixture.Audits.Entries[0].ActorKind)
            .IsEqualTo(machine ? AuditActorKind.Machine : AuditActorKind.HumanOperator);
    }

    [Test]
    [Category("CustomerMutationIdempotency")]
    public async Task UpdateCustomer_DistinctNewlineFieldsCannotReplayAnotherMutation()
    {
        var fixture = CreateMutationFixture();
        var created = await fixture.Human.Handle(new CreateCustomerAccountCommand(
            "Original", null, null, "create-key"), CancellationToken.None);
        var command = new UpdateCustomerAccountCommand(
            created.Value!.Id, created.Value.Revision, "Alpha\nBeta", "Gamma", null, "update-key");

        var first = await fixture.Human.Handle(command, CancellationToken.None);
        var replay = await fixture.Human.Handle(command, CancellationToken.None);
        var conflict = await fixture.Human.Handle(
            command with { DisplayName = "Alpha", ExternalReference = "Beta\nGamma" },
            CancellationToken.None);

        await Assert.That(first.IsSuccess).IsTrue();
        await Assert.That(replay.Value).IsEqualTo(first.Value);
        await Assert.That(conflict.IsSuccess).IsFalse();
        await Assert.That(conflict.Error!.Code).IsEqualTo("idempotency_key_conflict");
        await Assert.That(fixture.Customers.Count).IsEqualTo(1);
        await Assert.That(fixture.Audits.Entries.Count).IsEqualTo(2);
    }

    [Test]
    [Category("CustomerMutationIdempotency")]
    public async Task CustomerLifecycle_IdenticalArchiveAndRestoreReplayWithoutExtraAudit()
    {
        var fixture = CreateMutationFixture();
        var created = await fixture.Human.Handle(new CreateCustomerAccountCommand(
            "Customer", null, null, "create-key"), CancellationToken.None);
        var archive = new ArchiveCustomerAccountCommand(
            created.Value!.Id, created.Value.Revision, "archive-key");
        var archived = await fixture.Human.Handle(archive, CancellationToken.None);
        var archivedReplay = await fixture.Human.Handle(archive, CancellationToken.None);
        var restore = new RestoreCustomerAccountCommand(
            archived.Value!.Id, archived.Value.Revision, "restore-key");
        var restored = await fixture.Human.Handle(restore, CancellationToken.None);
        var restoredReplay = await fixture.Human.Handle(restore, CancellationToken.None);

        await Assert.That(archivedReplay.Value).IsEqualTo(archived.Value);
        await Assert.That(restored.IsSuccess).IsTrue();
        await Assert.That(restoredReplay.Value).IsEqualTo(restored.Value);
        await Assert.That(fixture.Customers.Count).IsEqualTo(1);
        await Assert.That(fixture.Audits.Entries.Count).IsEqualTo(3);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [Category("CustomerMutationIdempotency")]
    public async Task OldDevelopmentReceipt_ConflictsWithoutReinterpretationOrDeletion(bool machine)
    {
        var fixture = CreateMutationFixture();
        var receipt = IdempotencyRecord.CreateSha256(Guid.CreateVersion7(),
            machine ? "partner-customers.create" : "customers.create",
            machine ? ActivePartnerId.ToString("D") : "operator", "old-key",
            SHA256.HashData(Encoding.UTF8.GetBytes("Alpha\nBeta\nGamma\n")),
            Now, Now.AddHours(24));
        receipt.Complete(201, "{}", Now);
        await fixture.Receipts.TryAddAsync(receipt, CancellationToken.None);

        var result = machine
            ? await fixture.Machine.Handle(new CreatePartnerCustomerAccountCommand(
                "Alpha\nBeta", "Gamma", null, "old-key"), CancellationToken.None)
            : await fixture.Human.Handle(new CreateCustomerAccountCommand(
                "Alpha\nBeta", "Gamma", null, "old-key"), CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("idempotency_key_conflict");
        await Assert.That(fixture.Customers.Count).IsEqualTo(0);
        await Assert.That(fixture.Audits.Entries).IsEmpty();
        await Assert.That(await fixture.Receipts.GetAsync(
            receipt.Route, receipt.ActorId, receipt.Key, CancellationToken.None)).IsSameReferenceAs(receipt);
        await Assert.That(receipt.Result).IsEqualTo("{}");
    }

    private static MutationFixture CreateMutationFixture()
    {
        var partners = new StubPartnerRepository(PartnerAccount.Create(ActivePartnerId, "Partner", Now));
        var customers = new StubCustomerRepository();
        var audits = new AuditWriter();
        var clock = new FixedClock();
        var uuids = new UuidGenerator();
        var receipts = new IdempotencyRepository();
        var idempotency = new IdempotencyService(receipts, clock, uuids);
        var capacity = CapacityPolicyTestFixtures.Create(partners, customers);
        var unitOfWork = new ImmediateUnitOfWork();
        return new(
            new CreateCustomerAccountCommandHandler(partners, customers, capacity, idempotency,
                unitOfWork, audits, new Actor(false), new RequestContext(), uuids, clock),
            new CreatePartnerCustomerAccountCommandHandler(partners, customers, capacity, idempotency,
                unitOfWork, audits, new Actor(true), new RequestContext(), uuids, clock),
            customers, audits, receipts);
    }

    private sealed record MutationFixture(
        CreateCustomerAccountCommandHandler Human,
        CreatePartnerCustomerAccountCommandHandler Machine,
        StubCustomerRepository Customers,
        AuditWriter Audits,
        IdempotencyRepository Receipts);

    [Test]
    public async Task GetCustomerAccount_HidesAccountsOwnedByAnotherPartner()
    {
        var activePartner = PartnerAccount.Create(ActivePartnerId, "Active Partner", Now);
        var otherCustomer = CustomerAccount.Create(
            CustomerId,
            OtherPartnerId,
            "Other Customer",
            null,
            null,
            Now);
        var handler = new GetCustomerAccountQueryHandler(
            new StubPartnerRepository(activePartner),
            new StubCustomerRepository(otherCustomer));

        var result = await handler.Handle(
            new GetCustomerAccountQuery(CustomerId),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("customer_not_found");
    }

    [Test]
    public async Task ListCustomerAccounts_ReturnsOnlyActivePartnerAccounts()
    {
        var activePartner = PartnerAccount.Create(ActivePartnerId, "Active Partner", Now);
        var ownedCustomer = CustomerAccount.Create(
            CustomerId,
            ActivePartnerId,
            "Owned Customer",
            null,
            null,
            Now);
        var otherCustomer = CustomerAccount.Create(
            Guid.Parse("01980b17-fc00-7000-8000-000000000004"),
            OtherPartnerId,
            "Other Customer",
            null,
            null,
            Now);
        var partners = new StubPartnerRepository(activePartner);
        var customers = new StubCustomerRepository(ownedCustomer, otherCustomer);
        var handler = new ListCustomerAccountsQueryHandler(
            partners,
            customers,
            CapacityPolicyTestFixtures.Create(partners, customers));

        var result = await handler.Handle(
            new ListCustomerAccountsQuery(),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value!.Page.Items).HasSingleItem();
        await Assert.That(result.Value.Page.Items[0].Id).IsEqualTo(CustomerId);
    }

    private sealed class StubPartnerRepository(PartnerAccount activePartner)
        : IPartnerAccountRepository
    {
        public Task AcquireCapacityLockAsync(
            Guid partnerAccountId,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }

        public Task<PartnerAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(activePartner.Id == id ? activePartner : null);

        public Task<PartnerAccount?> GetActiveAsync(CancellationToken cancellationToken) =>
            Task.FromResult<PartnerAccount?>(activePartner);

        public Task AddAsync(PartnerAccount partnerAccount, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class StubCustomerRepository(params CustomerAccount[] initialCustomers)
        : ICustomerAccountRepository
    {
        private readonly List<CustomerAccount> customers = [..initialCustomers];
        public int Count => customers.Count;

        public Task<int> CountActiveAsync(
            Guid partnerAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(customers.Count(customer =>
                customer.PartnerAccountId == partnerAccountId
                && customer.Status == AccountStatus.Active));

        public Task<CustomerAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(customers.SingleOrDefault(customer => customer.Id == id));

        public Task<PaginatedResult<CustomerAccount>> ListAsync(
            IQuerySpecification<CustomerAccount> specification,
            CancellationToken cancellationToken)
        {
            var page = specification.Page ?? new PageRequest();
            IEnumerable<CustomerAccount> matches = specification.Criteria is null
                ? customers
                : customers.Where(specification.Criteria.Compile()).ToArray();
            return Task.FromResult(new PaginatedResult<CustomerAccount>(
                matches.Skip(page.Offset).Take(page.PageSize).ToArray(),
                page.PageNumber,
                page.PageSize,
                matches.LongCount()));
        }

        public Task<CustomerAccount?> GetByExternalReferenceAsync(
            Guid partnerAccountId, string externalReference, CancellationToken cancellationToken) =>
            Task.FromResult(customers.SingleOrDefault(customer =>
                customer.PartnerAccountId == partnerAccountId && customer.ExternalReference == externalReference));

        public Task AddAsync(CustomerAccount customerAccount, CancellationToken cancellationToken)
        {
            customers.Add(customerAccount);
            return Task.CompletedTask;
        }
    }

    private sealed class IdempotencyRepository : IIdempotencyRepository
    {
        private readonly List<IdempotencyRecord> records = [];
        public Task<IdempotencyRecord?> GetAsync(
            string route, string actorId, string key, CancellationToken cancellationToken) =>
            Task.FromResult(records.SingleOrDefault(record =>
                record.Route == route && record.ActorId == actorId && record.Key == key));

        public Task<bool> TryAddAsync(IdempotencyRecord record, CancellationToken cancellationToken)
        {
            records.Add(record);
            return Task.FromResult(true);
        }

        public Task<bool> CompleteAsync(Guid id, int statusCode, string? result,
            DateTimeOffset completedAt, CancellationToken cancellationToken)
        {
            records.Single(record => record.Id == id).Complete(statusCode, result, completedAt);
            return Task.FromResult(true);
        }

        public Task<bool> FailAsync(Guid id, int statusCode, string? result,
            DateTimeOffset completedAt, CancellationToken cancellationToken)
        {
            records.Single(record => record.Id == id).Fail(statusCode, result, completedAt);
            return Task.FromResult(true);
        }
    }

    private sealed class AuditWriter : IAuditWriter
    {
        public List<AuditEntry> Entries { get; } = [];
        public Task AppendAsync(AuditEntry entry, CancellationToken cancellationToken)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }
    }

    private sealed class ImmediateUnitOfWork : IUnitOfWork
    {
        public Task ExecuteInTransactionAsync(Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken) => operation(cancellationToken);
        public Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken) => operation(cancellationToken);
    }

    private sealed class Actor(bool machine) : ICurrentActor
    {
        public bool IsAuthenticated => true;
        public CurrentActorKind Kind => machine ? CurrentActorKind.PartnerMachine : CurrentActorKind.HumanOperator;
        public string? Subject => machine ? "partner-machine" : "operator";
        public Guid? PartnerAccountId => ActivePartnerId;
        public IReadOnlySet<string> Roles { get; } = new HashSet<string>();
        public IReadOnlySet<string> Scopes { get; } = new HashSet<string>();
        public Guid? SupportGrantId => null;
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }

    private sealed class RequestContext : IRequestContext
    {
        public string CorrelationId => "customer-idempotency";
    }

    private sealed class UuidGenerator : IUuidGenerator
    {
        public Guid New() => Guid.CreateVersion7();
    }
}
