// ABOUTME: Proves credential-file cleanup is staged, leased, fenced, and crash recoverable.
// ABOUTME: Verifies a worker never deletes a still-bound reference and safely repeats deletion.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Security;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class CredentialFileIntentProcessorTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 7, 19, 1, 0, 0, TimeSpan.Zero);
    private const string ConnectorReference =
        "connector:019920f13d4070008000000000000001";

    [Test]
    public async Task AuditIdentifiers_AreIndependentFromCredentialReference()
    {
        var fixture = CreateFixture();
        var intent = CredentialFileIntent.CreateDelete(
            CredentialFileKind.Connector,
            ConnectorReference,
            Now);
        await fixture.Repository.AddAsync(intent, CancellationToken.None);

        await Assert.That(await fixture.Processor.ProcessDueAsync(
            "worker-a",
            10,
            CancellationToken.None)).IsEqualTo(1);

        var audit = fixture.Audit.Entries.Single();
        var referenceId = ConnectorReference["connector:".Length..];
        var auditText = string.Join('|',
            audit.ResourceId,
            audit.CorrelationId,
            string.Join('|', audit.Metadata.Select(pair => $"{pair.Key}={pair.Value}")));
        await Assert.That(intent.Id.ToString("N")).IsNotEqualTo(referenceId);
        await Assert.That(audit.ResourceId).IsEqualTo(intent.Id.ToString("D"));
        await Assert.That(audit.CorrelationId).IsEqualTo(intent.Id.ToString("N"));
        await Assert.That(auditText).DoesNotContain(ConnectorReference);
        await Assert.That(auditText).DoesNotContain(referenceId);
        await Assert.That(auditText).DoesNotContain("credential-secret-canary");
        await Assert.That(auditText).DoesNotContain("/credential/path/canary");
    }

    [Test]
    public async Task StagedIntent_CannotBeClaimedEarly_AndCannotBindAfterClaim()
    {
        var dueAt = Now.AddMinutes(5);
        var intent = CredentialFileIntent.CreateStaged(
            CredentialFileKind.Connector,
            ConnectorReference,
            Now,
            dueAt);

        await Assert.That(intent.TryClaim("worker-a", dueAt.AddTicks(-1), TimeSpan.FromMinutes(1)))
            .IsFalse();
        intent.EnsureBindable(dueAt.AddTicks(-1));
        await Assert.That(intent.TryClaim("worker-a", dueAt, TimeSpan.FromMinutes(1))).IsTrue();

        var rejected = false;
        try
        {
            intent.EnsureBindable(dueAt);
        }
        catch (InvalidOperationException)
        {
            rejected = true;
        }

        await Assert.That(rejected).IsTrue();
        await Assert.That(intent.Purpose).IsEqualTo(CredentialFileIntentPurpose.Delete);
    }

    [Test]
    public async Task ExpiredLease_IsReclaimed_AndFormerOwnerIsFenced()
    {
        var intent = CredentialFileIntent.CreateDelete(
            CredentialFileKind.Connector,
            ConnectorReference,
            Now);
        var leaseEnd = Now.AddMinutes(1);

        await Assert.That(intent.TryClaim("worker-a", Now, TimeSpan.FromMinutes(1))).IsTrue();
        await Assert.That(intent.TryClaim("worker-b", leaseEnd.AddTicks(-1), TimeSpan.FromMinutes(1)))
            .IsFalse();

        var expired = false;
        try
        {
            intent.EnsureClaimOwner("worker-a", leaseEnd);
        }
        catch (InvalidOperationException)
        {
            expired = true;
        }

        await Assert.That(expired).IsTrue();
        await Assert.That(intent.TryClaim("worker-b", leaseEnd, TimeSpan.FromMinutes(1))).IsTrue();

        var fenced = false;
        try
        {
            intent.EnsureClaimOwner("worker-a", leaseEnd);
        }
        catch (InvalidOperationException)
        {
            fenced = true;
        }

        await Assert.That(fenced).IsTrue();
        intent.EnsureClaimOwner("worker-b", leaseEnd);
    }

    [Test]
    public async Task BoundReference_IsRetainedWithVisibleFailure_AndNeverDeleted()
    {
        var fixture = CreateFixture();
        var intent = CredentialFileIntent.CreateDelete(
            CredentialFileKind.Connector,
            ConnectorReference,
            Now);
        await fixture.Repository.AddAsync(intent, CancellationToken.None);
        fixture.Repository.SetReferenceBound(
            CredentialFileKind.Connector,
            ConnectorReference,
            true);

        var processed = await fixture.Processor.ProcessDueAsync(
            "worker-a",
            10,
            CancellationToken.None);

        await Assert.That(processed).IsEqualTo(0);
        await Assert.That(fixture.Stores.DeletedReferences).IsEmpty();
        await Assert.That(intent.Status).IsEqualTo(CredentialFileIntentStatus.Pending);
        await Assert.That(intent.LastFailureCode)
            .IsEqualTo("credential_reference_still_bound");
        await Assert.That(fixture.Audit.Entries.Select(entry => entry.Action))
            .Contains("credential-file.cleanup-failed");
    }

    [Test]
    public async Task StoreFailure_IsRetriedWithoutLosingIntent()
    {
        var fixture = CreateFixture();
        fixture.Stores.DeleteFailure = new UnauthorizedAccessException("permission denied");
        var intent = CredentialFileIntent.CreateDelete(
            CredentialFileKind.Connector,
            ConnectorReference,
            Now);
        await fixture.Repository.AddAsync(intent, CancellationToken.None);

        var processed = await fixture.Processor.ProcessDueAsync(
            "worker-a",
            10,
            CancellationToken.None);

        await Assert.That(processed).IsEqualTo(0);
        await Assert.That(fixture.Repository.Values).HasSingleItem();
        await Assert.That(intent.Status).IsEqualTo(CredentialFileIntentStatus.Pending);
        await Assert.That(intent.AttemptCount).IsEqualTo(1);
        await Assert.That(intent.LastFailureCode)
            .IsEqualTo("credential_file_store_unavailable");
        await Assert.That(intent.DueAt).IsEqualTo(Now.AddSeconds(5));
    }

    [Test]
    public async Task CrashAfterDeleteBeforeSettlement_ReclaimsAndRepeatsIdempotently()
    {
        var clock = new MutableClock(Now);
        var repository = new TestCredentialFileIntentRepository();
        var stores = new RecordingStores();
        var audit = new RecordingAuditWriter();
        var unitOfWork = new FailSecondTransactionUnitOfWork();
        var processor = CreateProcessor(repository, stores, audit, unitOfWork, clock);
        var intent = CredentialFileIntent.CreateDelete(
            CredentialFileKind.Connector,
            ConnectorReference,
            Now);
        await repository.AddAsync(intent, CancellationToken.None);

        var crashed = false;
        try
        {
            await processor.ProcessDueAsync("worker-a", 10, CancellationToken.None);
        }
        catch (InvalidOperationException)
        {
            crashed = true;
        }

        await Assert.That(crashed).IsTrue();
        await Assert.That(stores.DeletedReferences).Count().IsEqualTo(1);
        await Assert.That(repository.Values).HasSingleItem();

        clock.Advance(CredentialFileIntentProcessor.ClaimLease);
        var processed = await processor.ProcessDueAsync("worker-b", 10, CancellationToken.None);

        await Assert.That(processed).IsEqualTo(1);
        await Assert.That(stores.DeletedReferences).Count().IsEqualTo(2);
        await Assert.That(repository.Values).IsEmpty();
        await Assert.That(audit.Entries.Select(entry => entry.Action))
            .Contains("credential-file.deleted");
    }

    [Test]
    public async Task LeaseExpiryDuringDelete_FencesSettlementAndAllowsIdempotentReclaim()
    {
        var clock = new MutableClock(Now);
        var repository = new TestCredentialFileIntentRepository();
        var stores = new RecordingStores
        {
            AfterDelete = () => clock.Advance(CredentialFileIntentProcessor.ClaimLease)
        };
        var audit = new RecordingAuditWriter();
        var processor = CreateProcessor(
            repository,
            stores,
            audit,
            new ImmediateUnitOfWork(),
            clock);
        var intent = CredentialFileIntent.CreateDelete(
            CredentialFileKind.Connector,
            ConnectorReference,
            Now);
        await repository.AddAsync(intent, CancellationToken.None);

        await Assert.That(async () =>
                await processor.ProcessDueAsync("worker-a", 10, CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(stores.DeletedReferences).Count().IsEqualTo(1);
        await Assert.That(repository.Values).HasSingleItem();

        stores.AfterDelete = null;
        var processed = await processor.ProcessDueAsync("worker-b", 10, CancellationToken.None);

        await Assert.That(processed).IsEqualTo(1);
        await Assert.That(stores.DeletedReferences).Count().IsEqualTo(2);
        await Assert.That(repository.Values).IsEmpty();
    }

    private static ProcessorFixture CreateFixture()
    {
        var clock = new MutableClock(Now);
        var repository = new TestCredentialFileIntentRepository();
        var stores = new RecordingStores();
        var audit = new RecordingAuditWriter();
        return new(
            CreateProcessor(repository, stores, audit, new ImmediateUnitOfWork(), clock),
            repository,
            stores,
            audit);
    }

    private static CredentialFileIntentProcessor CreateProcessor(
        TestCredentialFileIntentRepository repository,
        RecordingStores stores,
        RecordingAuditWriter audit,
        IUnitOfWork unitOfWork,
        IClock clock) =>
        new(repository, stores, stores, stores, unitOfWork, audit, new UuidGenerator(), clock);

    private sealed record ProcessorFixture(
        CredentialFileIntentProcessor Processor,
        TestCredentialFileIntentRepository Repository,
        RecordingStores Stores,
        RecordingAuditWriter Audit);

    private sealed class MutableClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow { get; private set; } = utcNow;
        public void Advance(TimeSpan duration) => UtcNow = UtcNow.Add(duration);
    }

    private sealed class UuidGenerator : IUuidGenerator
    {
        public Guid New() => Guid.CreateVersion7();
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

    private sealed class FailSecondTransactionUnitOfWork : IUnitOfWork
    {
        private int _count;

        public async Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken)
        {
            if (++_count == 2)
            {
                throw new InvalidOperationException("simulated settlement crash");
            }

            await operation(cancellationToken);
        }

        public Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken)
        {
            _count++;
            return operation(cancellationToken);
        }
    }

    private sealed class RecordingStores :
        IConnectorCredentialStore,
        IMachineCredentialStore,
        IDeploymentBootstrapSecretStore
    {
        public List<string> DeletedReferences { get; } = [];
        public Exception? DeleteFailure { get; set; }
        public Action? AfterDelete { get; set; }

        public Task RevokeAsync(
            ConnectorCredentialReference reference,
            CancellationToken cancellationToken) => DeleteAsync(reference.Value);

        public Task RevokeAsync(
            MachineCredentialReference reference,
            CancellationToken cancellationToken) => DeleteAsync(reference.Value);

        public Task RevokeAsync(
            DeploymentBootstrapCredentialReference reference,
            CancellationToken cancellationToken) => DeleteAsync(reference.Value);

        Task<ConnectorCredentialReference> IConnectorCredentialStore.StoreAsync(
            ReadOnlyMemory<char> credential,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        Task<MachineCredentialReference> IMachineCredentialStore.StoreAsync(
            ReadOnlyMemory<char> credential,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<TResult> UseAsync<TResult>(
            ConnectorCredentialReference reference,
            UseCredentialAsync<TResult> useCredential,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<TResult> UseAsync<TResult>(
            MachineCredentialReference reference,
            UseCredentialAsync<TResult> useCredential,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<TResult> UseAsync<TResult>(
            UseCredentialAsync<TResult> useSecret,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task RotateAsync(
            ReadOnlyMemory<char> replacement,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ConnectorCredentialReference> RotateAsync(
            ConnectorCredentialReference reference,
            ReadOnlyMemory<char> replacement,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<MachineCredentialReference> RotateAsync(
            MachineCredentialReference reference,
            ReadOnlyMemory<char> replacement,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        private Task DeleteAsync(string reference)
        {
            DeletedReferences.Add(reference);
            AfterDelete?.Invoke();
            return DeleteFailure is null
                ? Task.CompletedTask
                : Task.FromException(DeleteFailure);
        }
    }
}
