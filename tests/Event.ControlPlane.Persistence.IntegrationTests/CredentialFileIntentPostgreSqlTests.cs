// ABOUTME: Exercises credential-intent claim fencing against real PostgreSQL row versions.
// ABOUTME: Proves concurrent workers have one winner and expired leases can be reclaimed.

using System.Reflection;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.InfrastructureConnections;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Security;
using Event.ControlPlane.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Event.ControlPlane.Persistence.IntegrationTests;

public sealed class CredentialFileIntentPostgreSqlTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 7, 19, 2, 0, 0, TimeSpan.Zero);
    private const string Reference = "connector:019920f23d4070008000000000000001";
    private const string CandidateReference = "connector:019920f23d4070008000000000000002";
    private const string FirstRotationReference = "connector:019920f23d4070008000000000000003";
    private const string SecondRotationReference = "connector:019920f23d4070008000000000000004";
    private const string DisplacedBootstrapReference =
        "deployment-bootstrap:019920f23d4070008000000000000005";

    [Test]
    public async Task RealPostgreSql_PrePartnerBootstrapCleanupSettlesWithSecretFreeAudit()
    {
        var administrativeConnection = Environment.GetEnvironmentVariable(
            "CONTROL_PLANE_POSTGRES_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(administrativeConnection))
        {
            Skip.Test("Set CONTROL_PLANE_POSTGRES_TEST_CONNECTION to run pre-partner cleanup.");
            return;
        }

        const string secretCanary = "pre-partner-bootstrap-secret-canary";
        var databaseName = $"cp_pre_partner_cleanup_{Guid.CreateVersion7():N}";
        var connectionString = await CreateDatabaseAsync(administrativeConnection, databaseName);
        var credentialDirectory = Path.Combine(
            Path.GetTempPath(),
            $"event-cp-pre-partner-cleanup-{Guid.CreateVersion7():N}");
        Directory.CreateDirectory(credentialDirectory);
        var store = new FileDeploymentBootstrapStore(credentialDirectory);
        var intent = CredentialFileIntent.CreateDelete(
            CredentialFileKind.DeploymentBootstrap,
            DisplacedBootstrapReference,
            Now);
        try
        {
            await store.SeedAsync(DisplacedBootstrapReference, secretCanary);
            await using (var seed = CreateContext(connectionString))
            {
                await seed.Database.MigrateAsync();
                seed.CredentialFileIntents.Add(intent);
                await seed.SaveChangesAsync();
            }

            await using (var workerContext = CreateContext(connectionString))
            {
                var worker = new CredentialFileIntentProcessor(
                    new CredentialFileIntentRepository(workerContext),
                    Throwing<IConnectorCredentialStore>(),
                    Throwing<IMachineCredentialStore>(),
                    store,
                    new ControlPlaneUnitOfWork(workerContext),
                    new AuditEntryRepository(workerContext),
                    new Version7UuidGenerator(),
                    new FixedClock(Now));
                await Assert.That(await worker.ProcessDueAsync(
                    "pre-partner-cleanup-worker",
                    10,
                    CancellationToken.None)).IsEqualTo(1);
            }

            await using var verification = CreateContext(connectionString);
            var audit = await verification.AuditEntries.AsNoTracking().SingleAsync();
            var due = await verification.CredentialFileIntents
                .AsNoTracking()
                .CountAsync(value => value.DueAt <= Now);
            var auditText = string.Join('|',
                audit.ResourceId,
                audit.CorrelationId,
                string.Join('|', audit.Metadata.Select(pair => $"{pair.Key}={pair.Value}")));
            await Assert.That(await verification.PartnerAccounts.CountAsync()).IsEqualTo(0);
            await Assert.That(await verification.CredentialFileIntents.CountAsync()).IsEqualTo(0);
            await Assert.That(due).IsEqualTo(0);
            await Assert.That(store.Exists(DisplacedBootstrapReference)).IsFalse();
            await Assert.That(audit.Action).IsEqualTo("credential-file.deleted");
            await Assert.That(audit.ResourceId).IsEqualTo(intent.Id.ToString("D"));
            await Assert.That(audit.CorrelationId).IsEqualTo(intent.Id.ToString("N"));
            await Assert.That(auditText).DoesNotContain(DisplacedBootstrapReference);
            await Assert.That(auditText).DoesNotContain(
                DisplacedBootstrapReference["deployment-bootstrap:".Length..]);
            await Assert.That(auditText).DoesNotContain(secretCanary);
            await Assert.That(auditText).DoesNotContain(credentialDirectory);
            await Assert.That(await verification.Database
                .SqlQueryRaw<bool>("SELECT partner_account_id IS NULL AS \"Value\" FROM audit_entries")
                .SingleAsync()).IsTrue();
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await DropDatabaseAsync(administrativeConnection, databaseName);
            Directory.Delete(credentialDirectory, recursive: true);
        }
    }

    [Test]
    public async Task RealPostgreSql_BindAndCleanupClaimAreMutuallyExclusive()
    {
        var administrativeConnection = Environment.GetEnvironmentVariable(
            "CONTROL_PLANE_POSTGRES_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(administrativeConnection))
        {
            Skip.Test("Set CONTROL_PLANE_POSTGRES_TEST_CONNECTION to run credential-intent fencing.");
            return;
        }

        var databaseName = $"cp_credential_bind_race_{Guid.CreateVersion7():N}";
        var connectionString = await CreateDatabaseAsync(administrativeConnection, databaseName);
        var partnerId = Guid.CreateVersion7();
        var connectionId = Guid.CreateVersion7();
        var dueAt = Now.AddMinutes(1);
        var credentialDirectory = Path.Combine(
            Path.GetTempPath(),
            $"event-cp-credential-bind-race-{Guid.CreateVersion7():N}");
        Directory.CreateDirectory(credentialDirectory);
        var store = new FileConnectorCredentialStore(credentialDirectory);
        try
        {
            await store.SeedAsync(CandidateReference);
            await using (var seed = CreateContext(connectionString))
            {
                await seed.Database.MigrateAsync();
                seed.PartnerAccounts.Add(PartnerAccount.Create(partnerId, "ISLAMU", Now));
                seed.InfrastructureConnections.Add(InfrastructureConnection.CreateCoolify(
                    connectionId,
                    partnerId,
                    new Uri("https://coolify.example"),
                    "7",
                    Reference,
                    [CoolifyTokenPermission.Read],
                    Now));
                seed.CredentialFileIntents.Add(CredentialFileIntent.CreateStaged(
                    CredentialFileKind.Connector,
                    CandidateReference,
                    Now,
                    dueAt));
                await seed.SaveChangesAsync();
            }

            var binderLoaded = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseBinder = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var binder = BindAfterWorkerAsync(
                connectionString,
                connectionId,
                dueAt.AddTicks(-1),
                binderLoaded,
                releaseBinder,
                timeout.Token);
            await binderLoaded.Task.WaitAsync(timeout.Token);

            await using (var workerContext = CreateContext(connectionString))
            {
                var worker = new CredentialFileIntentProcessor(
                    new CredentialFileIntentRepository(workerContext),
                    store,
                    Throwing<IMachineCredentialStore>(),
                    Throwing<IDeploymentBootstrapSecretStore>(),
                    new ControlPlaneUnitOfWork(workerContext),
                    new NullAuditWriter(),
                    new Version7UuidGenerator(),
                    new FixedClock(dueAt));
                await Assert.That(await worker.ProcessDueAsync(
                    "binder-race-worker",
                    10,
                    timeout.Token)).IsEqualTo(1);
            }

            releaseBinder.TrySetResult();
            await Assert.That(await binder).IsEqualTo(RaceOutcome.ConcurrencyLost);

            await using var verification = CreateContext(connectionString);
            var persistedConnection = await verification.InfrastructureConnections
                .AsNoTracking()
                .SingleAsync(timeout.Token);
            var persistedIntents = await verification.CredentialFileIntents
                .AsNoTracking()
                .ToArrayAsync(timeout.Token);
            await Assert.That(persistedConnection.CredentialReference).IsEqualTo(Reference);
            await Assert.That(persistedIntents).IsEmpty();
            await Assert.That(store.ListReferences()).IsEmpty();
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await DropDatabaseAsync(administrativeConnection, databaseName);
            Directory.Delete(credentialDirectory, recursive: true);
        }
    }

    [Test]
    public async Task RealPostgreSql_OverlappingRotationsDeleteEveryDisplacedFileAndKeepTheLiveFile()
    {
        var administrativeConnection = Environment.GetEnvironmentVariable(
            "CONTROL_PLANE_POSTGRES_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(administrativeConnection))
        {
            Skip.Test("Set CONTROL_PLANE_POSTGRES_TEST_CONNECTION to run credential rotation races.");
            return;
        }

        var databaseName = $"cp_credential_rotation_{Guid.CreateVersion7():N}";
        var connectionString = await CreateDatabaseAsync(administrativeConnection, databaseName);
        var credentialDirectory = Path.Combine(
            Path.GetTempPath(),
            $"event-cp-credential-rotation-{Guid.CreateVersion7():N}");
        Directory.CreateDirectory(credentialDirectory);
        var partnerId = Guid.CreateVersion7();
        var connectionId = Guid.CreateVersion7();
        var store = new FileConnectorCredentialStore(
            credentialDirectory,
            FirstRotationReference,
            SecondRotationReference);
        try
        {
            await store.SeedAsync(Reference);
            await using (var seed = CreateContext(connectionString))
            {
                await seed.Database.MigrateAsync();
                seed.PartnerAccounts.Add(PartnerAccount.Create(partnerId, "ISLAMU", Now));
                seed.InfrastructureConnections.Add(InfrastructureConnection.CreateCoolify(
                    connectionId,
                    partnerId,
                    new Uri("https://coolify.example"),
                    "7",
                    Reference,
                    [CoolifyTokenPermission.Read, CoolifyTokenPermission.Deploy],
                    Now));
                await seed.SaveChangesAsync();
            }

            await using var firstContext = CreateContext(connectionString);
            await using var secondContext = CreateContext(connectionString);
            var clock = new FixedClock(Now.AddMinutes(1));
            var validationGate = new OrderedValidationGate();
            var client = CreateOrderedCoolifyClient(validationGate);
            var firstHandler = CreateRotationHandler(firstContext, store, client, clock);
            var secondHandler = CreateRotationHandler(secondContext, store, client, clock);
            var command = new RotateCoolifyCredentialCommand(
                connectionId,
                [CoolifyTokenPermission.Read, CoolifyTokenPermission.Deploy],
                "rotation-test-secret".AsMemory());
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));

            var firstTask = firstHandler.Handle(command, timeout.Token);
            var secondTask = secondHandler.Handle(command, timeout.Token);
            var completedTask = await Task.WhenAny(firstTask, secondTask).WaitAsync(timeout.Token);
            var first = await completedTask;
            validationGate.ReleaseSecond();
            var second = await (ReferenceEquals(completedTask, firstTask) ? secondTask : firstTask);

            await Assert.That(first.IsSuccess).IsTrue();
            await Assert.That(second.IsSuccess).IsTrue();
            string liveReference;
            await using (var beforeCleanup = CreateContext(connectionString))
            {
                var persisted = await beforeCleanup.InfrastructureConnections
                    .AsNoTracking()
                    .SingleAsync(timeout.Token);
                var cleanupReferences = await beforeCleanup.CredentialFileIntents
                    .AsNoTracking()
                    .Select(intent => intent.CredentialReference)
                    .OrderBy(reference => reference)
                    .ToArrayAsync(timeout.Token);
                liveReference = persisted.RequireCredentialReference();
                await Assert.That(liveReference).IsNotEqualTo(Reference);
                await Assert.That(cleanupReferences).IsEquivalentTo(
                    new[] { Reference, FirstRotationReference, SecondRotationReference }
                        .Where(reference => !string.Equals(
                            reference,
                            liveReference,
                            StringComparison.Ordinal)));
            }

            await using (var cleanupContext = CreateContext(connectionString))
            {
                var processor = new CredentialFileIntentProcessor(
                    new CredentialFileIntentRepository(cleanupContext),
                    store,
                    Throwing<IMachineCredentialStore>(),
                    Throwing<IDeploymentBootstrapSecretStore>(),
                    new ControlPlaneUnitOfWork(cleanupContext),
                    new NullAuditWriter(),
                    new Version7UuidGenerator(),
                    new FixedClock(Now.AddMinutes(2)));
                var processed = await processor.ProcessDueAsync(
                    "rotation-cleanup-worker",
                    10,
                    timeout.Token);
                await Assert.That(processed).IsEqualTo(2);
            }

            await using var verification = CreateContext(connectionString);
            await Assert.That(await verification.CredentialFileIntents.CountAsync(timeout.Token))
                .IsEqualTo(0);
            await Assert.That(store.ListReferences()).IsEquivalentTo([liveReference]);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await DropDatabaseAsync(administrativeConnection, databaseName);
            Directory.Delete(credentialDirectory, recursive: true);
        }
    }

    [Test]
    public async Task RealPostgreSql_ConcurrentClaimHasOneWinner_AndExpiredLeaseIsReclaimed()
    {
        var administrativeConnection = Environment.GetEnvironmentVariable(
            "CONTROL_PLANE_POSTGRES_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(administrativeConnection))
        {
            Skip.Test("Set CONTROL_PLANE_POSTGRES_TEST_CONNECTION to run credential-intent fencing.");
            return;
        }

        var databaseName = $"cp_credential_intent_{Guid.CreateVersion7():N}";
        var connectionString = await CreateDatabaseAsync(administrativeConnection, databaseName);
        try
        {
            await using (var seed = CreateContext(connectionString))
            {
                await seed.Database.MigrateAsync();
                seed.CredentialFileIntents.Add(CredentialFileIntent.CreateDelete(
                    CredentialFileKind.Connector,
                    Reference,
                    Now));
                await seed.SaveChangesAsync();
            }

            var gate = new ClaimGate();
            var first = ClaimAsync(connectionString, "worker-a", gate);
            var second = ClaimAsync(connectionString, "worker-b", gate);
            ClaimOutcome[] outcomes = await Task.WhenAll(first, second);

            await Assert.That(outcomes.Count(value => value == ClaimOutcome.Claimed)).IsEqualTo(1);
            await Assert.That(outcomes.Count(value => value == ClaimOutcome.ConcurrencyLost))
                .IsEqualTo(1);

            await using var reclaimContext = CreateContext(connectionString);
            var reclaimRepository = new CredentialFileIntentRepository(reclaimContext);
            var reclaimUnitOfWork = new ControlPlaneUnitOfWork(reclaimContext);
            var reclaimed = await reclaimUnitOfWork.ExecuteInTransactionAsync(
                async cancellationToken =>
                {
                    var intent = await reclaimRepository.GetByReferenceAsync(
                        CredentialFileKind.Connector,
                        Reference,
                        cancellationToken);
                    return intent!.TryClaim(
                        "worker-c",
                        Now.Add(CredentialFileIntentProcessor.ClaimLease),
                        CredentialFileIntentProcessor.ClaimLease);
                },
                CancellationToken.None);

            await Assert.That(reclaimed).IsTrue();
            var persisted = await reclaimContext.CredentialFileIntents.AsNoTracking().SingleAsync();
            await Assert.That(persisted.ClaimOwner).IsEqualTo("worker-c");
            await Assert.That(persisted.AttemptCount).IsEqualTo(0);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await DropDatabaseAsync(administrativeConnection, databaseName);
        }
    }

    private static async Task<ClaimOutcome> ClaimAsync(
        string connectionString,
        string owner,
        ClaimGate gate)
    {
        await using var context = CreateContext(connectionString);
        var repository = new CredentialFileIntentRepository(context);
        var unitOfWork = new ControlPlaneUnitOfWork(context);
        try
        {
            return await unitOfWork.ExecuteInTransactionAsync(
                async cancellationToken =>
                {
                    var intent = await repository.GetByReferenceAsync(
                        CredentialFileKind.Connector,
                        Reference,
                        cancellationToken);
                    await gate.WaitAsync(cancellationToken);
                    return intent!.TryClaim(
                            owner,
                            Now,
                            CredentialFileIntentProcessor.ClaimLease)
                        ? ClaimOutcome.Claimed
                        : ClaimOutcome.NotClaimed;
                },
                CancellationToken.None);
        }
        catch (UnitOfWorkConcurrencyException)
        {
            return ClaimOutcome.ConcurrencyLost;
        }
    }

    private static async Task<RaceOutcome> BindAfterWorkerAsync(
        string connectionString,
        Guid connectionId,
        DateTimeOffset bindingAt,
        TaskCompletionSource binderLoaded,
        TaskCompletionSource releaseBinder,
        CancellationToken cancellationToken)
    {
        await using var context = CreateContext(connectionString);
        var repository = new CredentialFileIntentRepository(context);
        var unitOfWork = new ControlPlaneUnitOfWork(context);
        try
        {
            await unitOfWork.ExecuteInTransactionAsync(
                async token =>
                {
                    var connection = await context.InfrastructureConnections.SingleAsync(
                        value => value.Id == connectionId,
                        token);
                    var intent = await repository.GetByReferenceAsync(
                        CredentialFileKind.Connector,
                        CandidateReference,
                        token)
                        ?? throw new InvalidOperationException("The staged intent is unavailable.");
                    binderLoaded.TrySetResult();
                    await releaseBinder.Task.WaitAsync(token);
                    connection.ReplaceCredentialReference(CandidateReference, bindingAt);
                    intent.EnsureBindable(bindingAt);
                    repository.Remove(intent);
                },
                cancellationToken);
            return RaceOutcome.Succeeded;
        }
        catch (UnitOfWorkConcurrencyException)
        {
            return RaceOutcome.ConcurrencyLost;
        }
    }

    private static RotateCoolifyCredentialCommandHandler CreateRotationHandler(
        ControlPlaneDbContext context,
        IConnectorCredentialStore credentialStore,
        ICoolifyClient coolifyClient,
        IClock clock)
    {
        var connections = new ContextConnectionRepository(context);
        var unitOfWork = new ControlPlaneUnitOfWork(context);
        var credentialIntents = new CredentialFileIntentCoordinator(
            new CredentialFileIntentRepository(context),
            unitOfWork,
            clock,
            NullLogger<CredentialFileIntentCoordinator>.Instance);
        return new RotateCoolifyCredentialCommandHandler(
            new ActivePartnerConnectionAccess(new ContextPartnerRepository(context), connections),
            connections,
            credentialStore,
            coolifyClient,
            unitOfWork,
            clock,
            credentialIntents);
    }

    private static ICoolifyClient CreateOrderedCoolifyClient(OrderedValidationGate gate)
    {
        var client = DispatchProxy.Create<ICoolifyClient, OrderedCoolifyClientProxy>();
        ((OrderedCoolifyClientProxy)(object)client).Gate = gate;
        return client;
    }

    private static T Throwing<T>() where T : class
    {
        var value = DispatchProxy.Create<T, ThrowingProxy>();
        return value;
    }

    private static ControlPlaneDbContext CreateContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<ControlPlaneDbContext>();
        PersistenceServicesRegistration.ConfigureDatabase(options, connectionString);
        return new ControlPlaneDbContext(options.Options);
    }

    private static async Task<string> CreateDatabaseAsync(
        string administrativeConnection,
        string databaseName)
    {
        await using var connection = new NpgsqlConnection(administrativeConnection);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"CREATE DATABASE \"{databaseName}\"";
        await command.ExecuteNonQueryAsync();
        return new NpgsqlConnectionStringBuilder(administrativeConnection)
        {
            Database = databaseName
        }.ConnectionString;
    }

    private static async Task DropDatabaseAsync(
        string administrativeConnection,
        string databaseName)
    {
        await using var connection = new NpgsqlConnection(administrativeConnection);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE)";
        await command.ExecuteNonQueryAsync();
    }

    private enum ClaimOutcome
    {
        Claimed,
        NotClaimed,
        ConcurrencyLost
    }

    private enum RaceOutcome
    {
        Succeeded,
        ConcurrencyLost
    }

    private sealed class ContextConnectionRepository(ControlPlaneDbContext context)
        : IInfrastructureConnectionRepository
    {
        public Task<InfrastructureConnection?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken) =>
            context.InfrastructureConnections.SingleOrDefaultAsync(
                value => value.Id == id,
                cancellationToken);

        public async Task<InfrastructureConnection?> ReloadAsync(
            Guid id,
            CancellationToken cancellationToken)
        {
            var tracked = context.InfrastructureConnections.Local.SingleOrDefault(
                value => value.Id == id);
            if (tracked is null)
            {
                return await GetByIdAsync(id, cancellationToken);
            }

            await context.Entry(tracked).ReloadAsync(cancellationToken);
            return tracked;
        }

        public Task<PaginatedResult<InfrastructureConnection>> ListAsync(
            IQuerySpecification<InfrastructureConnection> specification,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(
            InfrastructureConnection connection,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class ContextPartnerRepository(ControlPlaneDbContext context)
        : IPartnerAccountRepository
    {
        public Task AcquireCapacityLockAsync(
            Guid partnerAccountId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<PartnerAccount?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken) =>
            context.PartnerAccounts.SingleOrDefaultAsync(
                value => value.Id == id,
                cancellationToken);

        public Task<PartnerAccount?> GetActiveAsync(CancellationToken cancellationToken) =>
            context.PartnerAccounts.SingleOrDefaultAsync(
                value => value.Status == AccountStatus.Active,
                cancellationToken);

        public Task AddAsync(
            PartnerAccount partnerAccount,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class FileConnectorCredentialStore : IConnectorCredentialStore
    {
        private readonly string _directory;
        private readonly Queue<string> _reserved;
        private readonly object _gate = new();

        public FileConnectorCredentialStore(string directory, params string[] reserved)
        {
            _directory = directory;
            _reserved = new Queue<string>(reserved);
        }

        public ConnectorCredentialReference ReserveReference()
        {
            lock (_gate)
            {
                return new ConnectorCredentialReference(_reserved.Dequeue());
            }
        }

        public Task SeedAsync(string reference) =>
            File.WriteAllBytesAsync(PathFor(reference), [1, 2, 3]);

        public Task StoreAsync(
            ConnectorCredentialReference reference,
            ReadOnlyMemory<char> credential,
            CancellationToken cancellationToken) =>
            File.WriteAllBytesAsync(PathFor(reference.Value), [4, 5, 6], cancellationToken);

        public Task<ConnectorCredentialReference> StoreAsync(
            ReadOnlyMemory<char> credential,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<TResult> UseAsync<TResult>(
            ConnectorCredentialReference reference,
            UseCredentialAsync<TResult> useCredential,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ConnectorCredentialReference> RotateAsync(
            ConnectorCredentialReference reference,
            ReadOnlyMemory<char> replacement,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task RevokeAsync(
            ConnectorCredentialReference reference,
            CancellationToken cancellationToken)
        {
            File.Delete(PathFor(reference.Value));
            return Task.CompletedTask;
        }

        public string[] ListReferences() => Directory
            .GetFiles(_directory, "*.credential")
            .Select(path => $"connector:{Path.GetFileNameWithoutExtension(path)}")
            .Order(StringComparer.Ordinal)
            .ToArray();

        private string PathFor(string reference) =>
            Path.Combine(_directory, $"{reference["connector:".Length..]}.credential");
    }

    private sealed class FileDeploymentBootstrapStore(string directory)
        : IDeploymentBootstrapSecretStore
    {
        public Task SeedAsync(string reference, string value) =>
            File.WriteAllTextAsync(PathFor(reference), value);

        public bool Exists(string reference) => File.Exists(PathFor(reference));

        public Task<TResult> UseAsync<TResult>(
            UseCredentialAsync<TResult> useSecret,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task RotateAsync(
            ReadOnlyMemory<char> replacement,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task RevokeAsync(
            DeploymentBootstrapCredentialReference reference,
            CancellationToken cancellationToken)
        {
            File.Delete(PathFor(reference.Value));
            return Task.CompletedTask;
        }

        private string PathFor(string reference) => Path.Combine(
            directory,
            $"deployment-bootstrap-{reference["deployment-bootstrap:".Length..]}.credential");
    }

    private sealed class OrderedValidationGate
    {
        private readonly TaskCompletionSource _secondArrived =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _releaseSecond =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _calls;

        public async Task<CommandResult<CoolifyConnectionCapabilities>> ValidateAsync(
            CancellationToken cancellationToken)
        {
            int call = Interlocked.Increment(ref _calls);
            if (call == 1)
            {
                await _secondArrived.Task.WaitAsync(cancellationToken);
            }
            else if (call == 2)
            {
                _secondArrived.TrySetResult();
                await _releaseSecond.Task.WaitAsync(cancellationToken);
            }
            else
            {
                throw new InvalidOperationException("Only two validation calls are expected.");
            }

            return CommandResult<CoolifyConnectionCapabilities>.Succeeded(new(
                "4.1.2",
                CoolifyCapabilityNames.SnapshotVersion,
                [CoolifyCapabilityNames.TeamRead, CoolifyCapabilityNames.ServicesRedeploy]));
        }

        public void ReleaseSecond() => _releaseSecond.TrySetResult();
    }

    private class OrderedCoolifyClientProxy : DispatchProxy
    {
        public OrderedValidationGate Gate { get; set; } = null!;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.Name == nameof(ICoolifyClient.ValidateConnectionAsync)
                ? Gate.ValidateAsync((CancellationToken)args![3]!)
                : throw new InvalidOperationException($"Unexpected Coolify call {targetMethod?.Name}.");
    }

    private class ThrowingProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            throw new InvalidOperationException($"Unexpected call {targetMethod?.Name}.");
    }

    private sealed class NullAuditWriter : IAuditWriter
    {
        public Task AppendAsync(AuditEntry auditEntry, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class FixedClock(DateTimeOffset value) : IClock
    {
        public DateTimeOffset UtcNow => value;
    }

    private sealed class Version7UuidGenerator : IUuidGenerator
    {
        public Guid New() => Guid.CreateVersion7();
    }

    private sealed class ClaimGate
    {
        private readonly TaskCompletionSource _ready =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _waiters;

        public async Task WaitAsync(CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _waiters) == 2)
            {
                _ready.TrySetResult();
            }

            await _ready.Task.WaitAsync(cancellationToken);
        }
    }
}
