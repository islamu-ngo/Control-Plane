// ABOUTME: Verifies DB-backed human actor enrollment, lifecycle gating, roles, and support context.
// ABOUTME: Proves Keycloak admission claims never become Control Plane application authority.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Support;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class CurrentActorEnrichmentTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 7, 14, 17, 0, 0, TimeSpan.Zero);
    private static readonly Guid OperatorId =
        Guid.Parse("01980f24-b800-7000-8000-000000000001");
    private static readonly Guid PartnerId =
        Guid.Parse("01980f24-b800-7000-8000-000000000002");
    private static readonly Guid CustomerId =
        Guid.Parse("01980f24-b800-7000-8000-000000000003");
    private static readonly Guid InstanceId =
        Guid.Parse("01980f24-b800-7000-8000-000000000004");
    private static readonly Guid GrantId =
        Guid.Parse("01980f24-b800-7000-8000-000000000005");

    [Test]
    public async Task UnknownSubject_IsEnrolledPendingWithoutAuthority()
    {
        var operators = new OperatorRepository();
        var enricher = CreateEnricher(operators);

        var profile = await enricher.EnrichHumanAsync("new-subject", null, CancellationToken.None);

        await Assert.That(profile.OperatorAccountId).IsEqualTo(OperatorId);
        await Assert.That(profile.OperatorStatus).IsEqualTo(OperatorAccountStatus.Pending);
        await Assert.That(profile.Roles).IsEmpty();
        await Assert.That(profile.PartnerAccountId).IsNull();
        await Assert.That(profile.SupportGrantId).IsNull();
        await Assert.That(operators.Accounts).HasSingleItem();
        await Assert.That(operators.SubjectLockCount).IsEqualTo(1);
    }

    [Test]
    public async Task ActiveOperator_ReceivesOnlyDatabaseApplicationRoles()
    {
        var account = OperatorAccount.EnrollPending(OperatorId, "active-subject", Now.AddMinutes(-2));
        account.Activate(
            [OperatorRole.Administrator, OperatorRole.Auditor],
            Now.AddMinutes(-1));
        var enricher = CreateEnricher(new OperatorRepository(account));

        var profile = await enricher.EnrichHumanAsync("active-subject", null, CancellationToken.None);
        await Assert.That(profile.Roles).IsEquivalentTo(["Administrator", "Auditor"]);
        await Assert.That(profile.OperatorStatus).IsEqualTo(OperatorAccountStatus.Active);
    }

    [Test]
    public async Task PendingAndDisabledOperators_FailProtectedAdmission()
    {
        var pending = OperatorAccount.EnrollPending(
            OperatorId,
            "pending-subject",
            Now.AddMinutes(-2));
        var disabled = OperatorAccount.CreateInitialOwner(
            Guid.Parse("01980f24-b800-7000-8000-000000000006"),
            "disabled-subject",
            Now.AddMinutes(-2));
        disabled.Disable(Now.AddMinutes(-1));

        foreach (var account in new[] { pending, disabled })
        {
            var profile = await CreateEnricher(new OperatorRepository(account))
                .EnrichHumanAsync(account.KeycloakSubject, null, CancellationToken.None);
            await Assert.That(profile.Roles).IsEmpty();
            await Assert.That(profile.OperatorStatus).IsEqualTo(account.Status);
        }
    }

    [Test]
    public async Task ActiveSubjectBoundGrant_IsLoadedOnlyForSupportEngineer()
    {
        var account = OperatorAccount.EnrollPending(OperatorId, "support-subject", Now.AddMinutes(-2));
        account.Activate([OperatorRole.SupportEngineer], Now.AddMinutes(-1));
        var grant = SupportGrant.Create(
            GrantId,
            PartnerId,
            CustomerId,
            InstanceId,
            "support-subject",
            "TICKET-1",
            "Investigate incident",
            SupportAccessMode.ReadOnly,
            [SupportGrantAction.ReadManagedInstance],
            Now.AddMinutes(-5),
            Now.AddMinutes(5),
            Now.AddMinutes(-6));
        var enricher = CreateEnricher(new OperatorRepository(account), grant);

        var profile = await enricher.EnrichHumanAsync(
            "support-subject",
            GrantId,
            CancellationToken.None);

        await Assert.That(profile.PartnerAccountId).IsEqualTo(PartnerId);
        await Assert.That(profile.SupportGrantId).IsEqualTo(GrantId);
    }

    private static CurrentActorEnricher CreateEnricher(
        OperatorRepository operators,
        SupportGrant? supportGrant = null) =>
        new(
            operators,
            new SupportGrantRepository(supportGrant),
            new ImmediateUnitOfWork(),
            new FixedUuidGenerator(),
            new FixedClock());

    private sealed class OperatorRepository(params OperatorAccount[] accounts)
        : IOperatorAccountRepository
    {
        public List<OperatorAccount> Accounts { get; } = [.. accounts];
        public int SubjectLockCount { get; private set; }

        public Task AcquireSubjectLockAsync(string keycloakSubject, CancellationToken cancellationToken)
        {
            SubjectLockCount++;
            return Task.CompletedTask;
        }

        public Task<OperatorAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Accounts.SingleOrDefault(account => account.Id == id));

        public Task<OperatorAccount?> GetByKeycloakSubjectAsync(
            string keycloakSubject,
            CancellationToken cancellationToken) =>
            Task.FromResult(Accounts.SingleOrDefault(
                account => account.KeycloakSubject == keycloakSubject));

        public Task<bool> HasActiveOwnerAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Accounts.Any(account => account.IsOwner));

        public Task<bool> HasActiveOwnerOtherThanAsync(
            Guid operatorAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<PaginatedResult<OperatorAccount>> ListAsync(
            IQuerySpecification<OperatorAccount> specification,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task AddAsync(OperatorAccount operatorAccount, CancellationToken cancellationToken)
        {
            Accounts.Add(operatorAccount);
            return Task.CompletedTask;
        }
    }

    private sealed class SupportGrantRepository(SupportGrant? grant) : ISupportGrantRepository
    {
        public Task<SupportGrant?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(grant?.Id == id ? grant : null);

        public Task<PaginatedResult<SupportGrant>> ListAsync(
            IQuerySpecification<SupportGrant> specification,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(SupportGrant supportGrant, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class ImmediateUnitOfWork : IUnitOfWork
    {
        public Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken) =>
            operation(cancellationToken);

        public Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken) =>
            operation(cancellationToken);
    }

    private sealed class FixedUuidGenerator : IUuidGenerator
    {
        public Guid New() => OperatorId;
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }
}
