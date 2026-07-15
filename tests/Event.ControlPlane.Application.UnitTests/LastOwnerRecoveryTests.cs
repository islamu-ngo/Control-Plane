// ABOUTME: Verifies the offline-only last-Owner recovery application transaction.
// ABOUTME: Proves closed initialization, optimistic revision, and secret-free immutable audit evidence.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Operators;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Evidence;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class LastOwnerRecoveryTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 14, 22, 0, 0, TimeSpan.Zero);
    private static readonly Guid OriginalOwnerId =
        Guid.Parse("01980fc9-6800-7000-8000-000000000001");
    private static readonly Guid TargetId =
        Guid.Parse("01980fc9-6800-7000-8000-000000000002");
    private static readonly Guid AuditId =
        Guid.Parse("01980fc9-6800-7000-8000-000000000003");

    [Test]
    public async Task ClosedInitializationWithoutOwner_RecoversExistingOperatorAndAuditsResult()
    {
        var target = DisabledAuditor();
        var repository = new OperatorRepository(target);
        var initialization = new InitializationRepository(closed: true);
        var audit = new AuditWriter();
        var service = CreateService(repository, initialization, audit);

        var result = await service.RecoverAsync(
            new RecoverLastOwnerRequest(TargetId, target.Revision, "root@maintenance-host", "recovery-001"),
            CancellationToken.None);

        await Assert.That(result.Status).IsEqualTo(LastOwnerRecoveryStatus.Recovered);
        await Assert.That(target.Status).IsEqualTo(OperatorAccountStatus.Active);
        await Assert.That(target.IsOwner).IsTrue();
        await Assert.That(initialization.Value.IsClosed).IsTrue();
        await Assert.That(initialization.Value.Revision).IsEqualTo(2);
        await Assert.That(initialization.LockCount).IsEqualTo(1);
        await Assert.That(audit.Entries).HasSingleItem();
        var evidence = audit.Entries[0];
        await Assert.That(evidence.ActorKind).IsEqualTo(AuditActorKind.Service);
        await Assert.That(evidence.ActorId).IsEqualTo("root@maintenance-host");
        await Assert.That(evidence.Action).IsEqualTo("operator.last-owner-recovery");
        await Assert.That(evidence.ResourceId).IsEqualTo(TargetId.ToString("D"));
        await Assert.That(evidence.Outcome).IsEqualTo(AuditOutcome.Succeeded);
        await Assert.That(evidence.Metadata["expectedRevision"]).IsEqualTo("3");
        await Assert.That(evidence.Metadata["previousStatus"]).IsEqualTo("Disabled");
        await Assert.That(evidence.Metadata["resultingStatus"]).IsEqualTo("Active");
        await Assert.That(evidence.Metadata.ContainsKey("keycloakSubject")).IsFalse();
    }

    [Test]
    public async Task ActiveOwnerExists_DeniesRecoveryWithoutMutatingTarget()
    {
        var owner = OperatorAccount.CreateInitialOwner(
            OriginalOwnerId,
            "owner-subject",
            Now.AddMinutes(-4));
        var target = DisabledAuditor();
        var audit = new AuditWriter();
        var service = CreateService(
            new OperatorRepository(owner, target),
            new InitializationRepository(closed: true),
            audit);

        var result = await service.RecoverAsync(
            new RecoverLastOwnerRequest(TargetId, target.Revision, "root@maintenance-host", "recovery-002"),
            CancellationToken.None);

        await Assert.That(result.Status).IsEqualTo(LastOwnerRecoveryStatus.ActiveOwnerPresent);
        await Assert.That(target.Status).IsEqualTo(OperatorAccountStatus.Disabled);
        await Assert.That(target.IsOwner).IsFalse();
        await Assert.That(audit.Entries).HasSingleItem();
        await Assert.That(audit.Entries[0].Outcome).IsEqualTo(AuditOutcome.Denied);
        await Assert.That(audit.Entries[0].Metadata["result"]).IsEqualTo("ActiveOwnerPresent");
    }

    [Test]
    public async Task StaleRevision_DeniesRecoveryBeforeMutation()
    {
        var target = DisabledAuditor();
        var audit = new AuditWriter();
        var service = CreateService(
            new OperatorRepository(target),
            new InitializationRepository(closed: true),
            audit);

        var result = await service.RecoverAsync(
            new RecoverLastOwnerRequest(TargetId, target.Revision - 1, "root@maintenance-host", "recovery-003"),
            CancellationToken.None);

        await Assert.That(result.Status).IsEqualTo(LastOwnerRecoveryStatus.RevisionMismatch);
        await Assert.That(target.Status).IsEqualTo(OperatorAccountStatus.Disabled);
        await Assert.That(target.Revision).IsEqualTo(3);
        await Assert.That(audit.Entries).HasSingleItem();
        await Assert.That(audit.Entries[0].Outcome).IsEqualTo(AuditOutcome.Denied);
    }

    [Test]
    public async Task OpenInitialization_DeniesRecoveryAndPreservesState()
    {
        var target = DisabledAuditor();
        var audit = new AuditWriter();
        var initialization = new InitializationRepository(closed: false);
        var service = CreateService(new OperatorRepository(target), initialization, audit);

        var result = await service.RecoverAsync(
            new RecoverLastOwnerRequest(TargetId, target.Revision, "root@maintenance-host", "recovery-004"),
            CancellationToken.None);

        await Assert.That(result.Status).IsEqualTo(LastOwnerRecoveryStatus.InitializationOpen);
        await Assert.That(initialization.Value.IsClosed).IsFalse();
        await Assert.That(target.Status).IsEqualTo(OperatorAccountStatus.Disabled);
        await Assert.That(audit.Entries).HasSingleItem();
        await Assert.That(audit.Entries[0].Outcome).IsEqualTo(AuditOutcome.Denied);
    }

    private static LastOwnerRecoveryService CreateService(
        OperatorRepository repository,
        InitializationRepository initialization,
        AuditWriter audit) =>
        new(
            repository,
            initialization,
            audit,
            new ImmediateUnitOfWork(),
            new FixedClock(),
            new FixedUuidGenerator());

    private static OperatorAccount DisabledAuditor()
    {
        var target = OperatorAccount.EnrollPending(TargetId, "target-subject", Now.AddMinutes(-4));
        target.Activate([OperatorRole.Auditor], Now.AddMinutes(-3));
        target.Disable(Now.AddMinutes(-2));
        return target;
    }

    private sealed class OperatorRepository(params OperatorAccount[] accounts)
        : IOperatorAccountRepository
    {
        private readonly List<OperatorAccount> _accounts = [.. accounts];

        public Task AcquireSubjectLockAsync(string keycloakSubject, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<OperatorAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(_accounts.SingleOrDefault(account => account.Id == id));

        public Task<OperatorAccount?> GetByKeycloakSubjectAsync(
            string keycloakSubject,
            CancellationToken cancellationToken) =>
            Task.FromResult(_accounts.SingleOrDefault(account => account.KeycloakSubject == keycloakSubject));

        public Task<bool> HasActiveOwnerAsync(CancellationToken cancellationToken) =>
            Task.FromResult(_accounts.Any(account => account.IsOwner));

        public Task<bool> HasActiveOwnerOtherThanAsync(
            Guid operatorAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(_accounts.Any(account => account.Id != operatorAccountId && account.IsOwner));

        public Task<PaginatedResult<OperatorAccount>> ListAsync(
            IQuerySpecification<OperatorAccount> specification,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(OperatorAccount operatorAccount, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class InitializationRepository : IControlPlaneInitializationRepository
    {
        public InitializationRepository(bool closed)
        {
            Value = ControlPlaneInitialization.CreateOpen(Now.AddMinutes(-6));
            if (closed)
            {
                Value.Close(OriginalOwnerId, Now.AddMinutes(-5));
            }
        }

        public ControlPlaneInitialization Value { get; }
        public int LockCount { get; private set; }

        public Task<ControlPlaneInitialization?> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult<ControlPlaneInitialization?>(Value);

        public Task<ControlPlaneInitialization> GetForUpdateAsync(CancellationToken cancellationToken)
        {
            LockCount++;
            return Task.FromResult(Value);
        }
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

    private sealed class FixedUuidGenerator : IUuidGenerator
    {
        public Guid New() => AuditId;
    }
}
