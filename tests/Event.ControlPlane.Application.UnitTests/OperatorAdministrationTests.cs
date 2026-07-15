// ABOUTME: Verifies Pending self-observation and Owner-governed operator lifecycle administration.
// ABOUTME: Proves fixed-role authority, optimistic revisions, and the locked last-active-Owner invariant.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Operators;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class OperatorAdministrationTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 7, 14, 20, 0, 0, TimeSpan.Zero);
    private static readonly Guid OwnerId =
        Guid.Parse("01980fc9-6800-7000-8000-000000000001");
    private static readonly Guid TargetId =
        Guid.Parse("01980fc9-6800-7000-8000-000000000002");

    [Test]
    public async Task PendingOperator_CanObserveOnlyItsOwnEnrollment()
    {
        var pending = OperatorAccount.EnrollPending(TargetId, "pending-subject", Now.AddMinutes(-2));
        var repository = new OperatorRepository(pending);
        var handler = CreateHandler(repository, new Actor(pending));

        var own = await handler.Handle(new GetCurrentOperatorQuery(), CancellationToken.None);
        var other = await handler.Handle(new GetOperatorAccountQuery(OwnerId), CancellationToken.None);

        await Assert.That(own.IsSuccess).IsTrue();
        await Assert.That(own.Value!.Id).IsEqualTo(TargetId);
        await Assert.That(own.Value.Status).IsEqualTo(OperatorAccountStatus.Pending);
        await Assert.That(own.Value.Roles).IsEmpty();
        await Assert.That(own.Value.AllowedActions).IsEmpty();
        await Assert.That(other.Error!.Code).IsEqualTo("operator_owner_required");
    }

    [Test]
    public async Task Owner_CanActivatePendingOperatorWithFixedRoles()
    {
        var owner = Owner();
        var pending = OperatorAccount.EnrollPending(TargetId, "pending-subject", Now.AddMinutes(-2));
        var repository = new OperatorRepository(owner, pending);
        var locks = new InitializationRepository();
        var handler = CreateHandler(repository, new Actor(owner), locks);

        var result = await handler.Handle(
            new ActivateOperatorCommand(
                TargetId,
                pending.Revision,
                [OperatorRole.OperationsEngineer, OperatorRole.Auditor]),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(pending.Status).IsEqualTo(OperatorAccountStatus.Active);
        await Assert.That(pending.RoleAssignments.Select(assignment => assignment.Role))
            .IsEquivalentTo([OperatorRole.OperationsEngineer, OperatorRole.Auditor]);
        await Assert.That(locks.LockCount).IsEqualTo(1);
    }

    [Test]
    public async Task Administrator_CannotAdministerOperatorsOrOwnerAuthority()
    {
        var administrator = OperatorAccount.EnrollPending(
            OwnerId,
            "administrator-subject",
            Now.AddMinutes(-3));
        administrator.Activate([OperatorRole.Administrator], Now.AddMinutes(-2));
        var pending = OperatorAccount.EnrollPending(TargetId, "pending-subject", Now.AddMinutes(-2));
        var handler = CreateHandler(
            new OperatorRepository(administrator, pending),
            new Actor(administrator));

        var activate = await handler.Handle(
            new ActivateOperatorCommand(TargetId, pending.Revision, [OperatorRole.Owner]),
            CancellationToken.None);

        await Assert.That(activate.Error!.Code).IsEqualTo("operator_owner_required");
        await Assert.That(pending.Status).IsEqualTo(OperatorAccountStatus.Pending);
    }

    [Test]
    public async Task LastActiveOwner_CannotBeDisabledOrLoseOwnerRole()
    {
        var owner = Owner();
        var repository = new OperatorRepository(owner);
        var handler = CreateHandler(repository, new Actor(owner));

        var disable = await handler.Handle(
            new DisableOperatorCommand(owner.Id, owner.Revision),
            CancellationToken.None);
        var revoke = await handler.Handle(
            new RevokeOperatorRoleCommand(owner.Id, owner.Revision, OperatorRole.Owner),
            CancellationToken.None);

        await Assert.That(disable.Error!.Code).IsEqualTo("last_active_owner_required");
        await Assert.That(revoke.Error!.Code).IsEqualTo("last_active_owner_required");
        await Assert.That(owner.IsOwner).IsTrue();
    }

    [Test]
    public async Task StatusAndRoleWrites_RejectStaleRevisionBeforeMutation()
    {
        var owner = Owner();
        var target = OperatorAccount.EnrollPending(TargetId, "target-subject", Now.AddMinutes(-3));
        target.Activate([OperatorRole.Auditor], Now.AddMinutes(-2));
        var handler = CreateHandler(new OperatorRepository(owner, target), new Actor(owner));

        var result = await handler.Handle(
            new GrantOperatorRoleCommand(target.Id, target.Revision - 1, OperatorRole.OperationsEngineer),
            CancellationToken.None);

        await Assert.That(result.Error!.Code).IsEqualTo("operator_revision_mismatch");
        await Assert.That(target.HasRole(OperatorRole.OperationsEngineer)).IsFalse();
    }

    private static OperatorAdministrationHandler CreateHandler(
        OperatorRepository repository,
        ICurrentActor actor,
        InitializationRepository? initialization = null) =>
        new(
            repository,
            initialization ?? new InitializationRepository(),
            new ImmediateUnitOfWork(),
            actor,
            new FixedClock());

    private static OperatorAccount Owner() =>
        OperatorAccount.CreateInitialOwner(OwnerId, "owner-subject", Now.AddMinutes(-3));

    private sealed class Actor(OperatorAccount account) : ICurrentActor
    {
        public bool IsAuthenticated => true;
        public CurrentActorKind Kind => CurrentActorKind.HumanOperator;
        public string? Subject => account.KeycloakSubject;
        public Guid? PartnerAccountId => null;
        public IReadOnlySet<string> Roles { get; } = new HashSet<string>(
            account.RoleAssignments.Select(assignment => assignment.Role.ToString()),
            StringComparer.Ordinal);
        public IReadOnlySet<string> Scopes { get; } = new HashSet<string> { "control-plane.operator" };
        public Guid? SupportGrantId => null;
        public Guid? OperatorAccountId => account.Id;
        public OperatorAccountStatus? OperatorStatus => account.Status;
    }

    private sealed class OperatorRepository(params OperatorAccount[] accounts)
        : IOperatorAccountRepository
    {
        public List<OperatorAccount> Accounts { get; } = [.. accounts];

        public Task AcquireSubjectLockAsync(string keycloakSubject, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<OperatorAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Accounts.SingleOrDefault(account => account.Id == id));

        public Task<OperatorAccount?> GetByKeycloakSubjectAsync(
            string keycloakSubject,
            CancellationToken cancellationToken) =>
            Task.FromResult(Accounts.SingleOrDefault(account => account.KeycloakSubject == keycloakSubject));

        public Task<bool> HasActiveOwnerAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Accounts.Any(account => account.IsOwner));

        public Task<bool> HasActiveOwnerOtherThanAsync(
            Guid operatorAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Accounts.Any(account =>
                account.Id != operatorAccountId && account.IsOwner));

        public Task<PaginatedResult<OperatorAccount>> ListAsync(
            IQuerySpecification<OperatorAccount> specification,
            CancellationToken cancellationToken)
        {
            var page = specification.Page ?? new PageRequest();
            var items = Accounts.Skip(page.Offset).Take(page.PageSize).ToArray();
            return Task.FromResult(new PaginatedResult<OperatorAccount>(
                items,
                page.PageNumber,
                page.PageSize,
                Accounts.Count));
        }

        public Task AddAsync(OperatorAccount operatorAccount, CancellationToken cancellationToken)
        {
            Accounts.Add(operatorAccount);
            return Task.CompletedTask;
        }
    }

    private sealed class InitializationRepository : IControlPlaneInitializationRepository
    {
        private readonly ControlPlaneInitialization _initialization = ClosedInitialization();
        public int LockCount { get; private set; }

        public Task<ControlPlaneInitialization?> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult<ControlPlaneInitialization?>(_initialization);

        public Task<ControlPlaneInitialization> GetForUpdateAsync(CancellationToken cancellationToken)
        {
            LockCount++;
            return Task.FromResult(_initialization);
        }

        private static ControlPlaneInitialization ClosedInitialization()
        {
            var initialization = ControlPlaneInitialization.CreateOpen(Now.AddMinutes(-4));
            initialization.Close(OwnerId, Now.AddMinutes(-3));
            return initialization;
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

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }
}
