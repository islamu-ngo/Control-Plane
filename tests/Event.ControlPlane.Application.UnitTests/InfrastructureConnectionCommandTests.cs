// ABOUTME: Verifies single-partner bootstrap and lossless Coolify credential-rotation decisions.
// ABOUTME: Proves provider rejection cannot mutate or delete a known-good connector credential.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.InfrastructureConnections;
using Event.ControlPlane.Application.Features.Partners;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Security;
using Microsoft.Extensions.Logging.Abstractions;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class InfrastructureConnectionCommandTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 7, 11, 20, 0, 0, TimeSpan.Zero);
    private static readonly Guid PartnerId =
        Guid.Parse("01980ae1-0800-7000-8000-000000000001");
    private static readonly Guid ConnectionId =
        Guid.Parse("01980ae1-0800-7000-8000-000000000002");
    private const string KnownGoodReference =
        "connector:01980ae1080070008000000000000003";
    private const string CandidateReference =
        "connector:01980ae1080070008000000000000004";
    private const string SecondCandidateReference =
        "connector:01980ae1080070008000000000000005";

    [Test]
    public async Task BootstrapPartner_ReplaysTheServerGeneratedActivePartner()
    {
        var partnerRepository = new StubPartnerRepository();
        var unitOfWork = new RecordingUnitOfWork();
        var handler = new BootstrapPartnerAccountCommandHandler(
            partnerRepository,
            unitOfWork,
            new FixedUuidGenerator(PartnerId),
            new FixedClock(Now));

        var first = await handler.Handle(
            new BootstrapPartnerAccountCommand("Official Hosting Partner"),
            CancellationToken.None);
        var replay = await handler.Handle(
            new BootstrapPartnerAccountCommand("Official Hosting Partner"),
            CancellationToken.None);

        await Assert.That(first.IsSuccess).IsTrue();
        await Assert.That(replay.IsSuccess).IsTrue();
        await Assert.That(first.Value!.Id).IsEqualTo(PartnerId);
        await Assert.That(replay.Value!.Id).IsEqualTo(PartnerId);
        await Assert.That(partnerRepository.AddCount).IsEqualTo(1);
        await Assert.That(unitOfWork.ExecutionCount).IsEqualTo(2);
    }

    [Test]
    public async Task FailedRotation_QueuesOnlyCandidateCleanupWithoutBindingIt()
    {
        var partner = PartnerAccount.Create(PartnerId, "Partner", Now);
        var connection = InfrastructureConnection.CreateCoolify(
            ConnectionId,
            PartnerId,
            new Uri("https://coolify.example"),
            "7",
            KnownGoodReference,
            [CoolifyTokenPermission.Read, CoolifyTokenPermission.Deploy],
            Now);
        connection.RecordSuccessfulValidation(
            "4.1.2",
            CoolifyCapabilityNames.SnapshotVersion,
            [CoolifyCapabilityNames.TeamRead, CoolifyCapabilityNames.ServicesRedeploy],
            Now.AddMinutes(1));
        var partnerRepository = new StubPartnerRepository(partner);
        var connectionRepository = new StubConnectionRepository(connection);
        var credentialStore = new RecordingCredentialStore(
            new ConnectorCredentialReference(CandidateReference));
        var unitOfWork = new RecordingUnitOfWork();
        var clock = new FixedClock(Now.AddMinutes(2));
        var intentFixture = CredentialFileIntentTestSupport.Create(unitOfWork, clock);
        var handler = new RotateCoolifyCredentialCommandHandler(
            new ActivePartnerConnectionAccess(partnerRepository, connectionRepository),
            connectionRepository,
            credentialStore,
            new RejectingCoolifyClient(),
            unitOfWork,
            clock,
            intentFixture.Coordinator);

        var result = await handler.Handle(
            new RotateCoolifyCredentialCommand(
                ConnectionId,
                [CoolifyTokenPermission.Read, CoolifyTokenPermission.Deploy],
                "replacement-token".AsMemory()),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("coolify_authentication_failed");
        await Assert.That(unitOfWork.ExecutionCount).IsEqualTo(2);
        await Assert.That(connection.CredentialReference).IsEqualTo(KnownGoodReference);
        await Assert.That(connection.LastValidationSucceeded).IsTrue();
        await Assert.That(connection.LastSuccessfulValidationAt).IsEqualTo(Now.AddMinutes(1));
        await Assert.That(connection.Capabilities).IsEquivalentTo(
            [CoolifyCapabilityNames.TeamRead, CoolifyCapabilityNames.ServicesRedeploy]);
        await Assert.That(credentialStore.Revoked).IsEmpty();
        await Assert.That(intentFixture.Repository.Values).HasSingleItem();
        await Assert.That(intentFixture.Repository.Values.Single().CredentialReference)
            .IsEqualTo(CandidateReference);
        await Assert.That(intentFixture.Repository.Values.Single().Purpose)
            .IsEqualTo(CredentialFileIntentPurpose.Delete);
    }

    [Test]
    public async Task SuccessfulRotation_ReloadsConnectionInsideTransaction()
    {
        var partner = PartnerAccount.Create(PartnerId, "Partner", Now);
        var connection = InfrastructureConnection.CreateCoolify(
            ConnectionId,
            PartnerId,
            new Uri("https://coolify.example"),
            "7",
            KnownGoodReference,
            [CoolifyTokenPermission.Read, CoolifyTokenPermission.Deploy],
            Now);
        var partnerRepository = new StubPartnerRepository(partner);
        var connectionRepository = new StubConnectionRepository(connection);
        var credentialStore = new RecordingCredentialStore(
            new ConnectorCredentialReference(CandidateReference));
        var unitOfWork = new RecordingUnitOfWork();
        var clock = new FixedClock(Now.AddMinutes(1));
        var intentFixture = CredentialFileIntentTestSupport.Create(unitOfWork, clock);
        var handler = new RotateCoolifyCredentialCommandHandler(
            new ActivePartnerConnectionAccess(partnerRepository, connectionRepository),
            connectionRepository,
            credentialStore,
            new RejectingCoolifyClient(succeeds: true),
            unitOfWork,
            clock,
            intentFixture.Coordinator);

        var result = await handler.Handle(
            new RotateCoolifyCredentialCommand(
                ConnectionId,
                [CoolifyTokenPermission.Read, CoolifyTokenPermission.Deploy],
                "replacement-token".AsMemory()),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(connectionRepository.ReloadCount).IsEqualTo(1);
        await Assert.That(connection.CredentialReference).IsEqualTo(CandidateReference);
        await Assert.That(credentialStore.Revoked).IsEmpty();
        await Assert.That(intentFixture.Repository.Values).HasSingleItem();
        await Assert.That(intentFixture.Repository.Values.Single().CredentialReference)
            .IsEqualTo(KnownGoodReference);
        await Assert.That(intentFixture.Repository.Values.Single().Purpose)
            .IsEqualTo(CredentialFileIntentPurpose.Delete);
    }

    [Test]
    public async Task OverlappingRotations_QueueEveryReferenceDisplacedByTheFinalBind()
    {
        var partner = PartnerAccount.Create(PartnerId, "Partner", Now);
        var connection = InfrastructureConnection.CreateCoolify(
            ConnectionId,
            PartnerId,
            new Uri("https://coolify.example"),
            "7",
            KnownGoodReference,
            [CoolifyTokenPermission.Read, CoolifyTokenPermission.Deploy],
            Now);
        var partnerRepository = new StubPartnerRepository(partner);
        var connectionRepository = new StubConnectionRepository(connection);
        var stagingUnitOfWork = new RecordingUnitOfWork();
        var clock = new FixedClock(Now.AddMinutes(1));
        var intentRepository = new TestCredentialFileIntentRepository();
        var credentialIntents = new CredentialFileIntentCoordinator(
            intentRepository,
            stagingUnitOfWork,
            clock,
            NullLogger<CredentialFileIntentCoordinator>.Instance);
        var validationGate = new TwoCallerGate();
        var transactionGate = new SequencedTransactionGate();
        var coolifyClient = new RejectingCoolifyClient(
            succeeds: true,
            beforeResult: validationGate.WaitAsync);
        var firstHandler = new RotateCoolifyCredentialCommandHandler(
            new ActivePartnerConnectionAccess(partnerRepository, connectionRepository),
            connectionRepository,
            new RecordingCredentialStore(new ConnectorCredentialReference(CandidateReference)),
            coolifyClient,
            new SequencedUnitOfWork(transactionGate, first: true),
            clock,
            credentialIntents);
        var secondHandler = new RotateCoolifyCredentialCommandHandler(
            new ActivePartnerConnectionAccess(partnerRepository, connectionRepository),
            connectionRepository,
            new RecordingCredentialStore(new ConnectorCredentialReference(SecondCandidateReference)),
            coolifyClient,
            new SequencedUnitOfWork(transactionGate, first: false),
            clock,
            credentialIntents);
        var command = new RotateCoolifyCredentialCommand(
            ConnectionId,
            [CoolifyTokenPermission.Read, CoolifyTokenPermission.Deploy],
            "replacement-token".AsMemory());

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        CommandResult<InfrastructureConnectionView>[] results = await Task.WhenAll(
            firstHandler.Handle(command, timeout.Token),
            secondHandler.Handle(command, timeout.Token));

        await Assert.That(results.All(result => result.IsSuccess)).IsTrue();
        string activeReference = connection.RequireCredentialReference();
        string[] cleanupReferences = intentRepository.Values
            .Select(intent => intent.CredentialReference)
            .Order(StringComparer.Ordinal)
            .ToArray();
        string[] expectedCleanup = new[]
            {
                KnownGoodReference,
                CandidateReference,
                SecondCandidateReference
            }
            .Where(reference => !string.Equals(reference, activeReference, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToArray();
        await Assert.That(cleanupReferences).IsEquivalentTo(expectedCleanup);
        await Assert.That(intentRepository.Values.All(intent =>
            intent.Purpose == CredentialFileIntentPurpose.Delete)).IsTrue();
    }

    [Test]
    public async Task Validation_DoesNotApplyAnObservationToAConcurrentlyRotatedCredential()
    {
        var partner = PartnerAccount.Create(PartnerId, "Partner", Now);
        var connection = InfrastructureConnection.CreateCoolify(
            ConnectionId,
            PartnerId,
            new Uri("https://coolify.example"),
            "7",
            KnownGoodReference,
            [CoolifyTokenPermission.Read],
            Now);
        var connections = new StubConnectionRepository(connection);
        var handler = new ValidateCoolifyConnectionCommandHandler(
            new ActivePartnerConnectionAccess(new StubPartnerRepository(partner), connections),
            connections,
            new RejectingCoolifyClient(
                succeeds: true,
                beforeResult: _ =>
                {
                    connection.ReplaceCredentialReference(
                        SecondCandidateReference,
                        Now.AddMinutes(1));
                    return Task.CompletedTask;
                }),
            new RecordingUnitOfWork(),
            new FixedClock(Now.AddMinutes(2)));

        var result = await handler.Handle(
            new ValidateCoolifyConnectionCommand(ConnectionId),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("coolify_credential_changed");
        await Assert.That(connection.CredentialReference).IsEqualTo(SecondCandidateReference);
        await Assert.That(connection.LastValidationSucceeded).IsNull();
        await Assert.That(connection.LastSuccessfulValidationAt).IsNull();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Validation_ReturnsConflictWhenConnectionIsDisabledOrRevokedDuringObservation(
        bool revoke)
    {
        var partner = PartnerAccount.Create(PartnerId, "Partner", Now);
        var connection = InfrastructureConnection.CreateCoolify(
            ConnectionId,
            PartnerId,
            new Uri("https://coolify.example"),
            "7",
            KnownGoodReference,
            [CoolifyTokenPermission.Read],
            Now);
        var connections = new StubConnectionRepository(connection);
        var handler = new ValidateCoolifyConnectionCommandHandler(
            new ActivePartnerConnectionAccess(new StubPartnerRepository(partner), connections),
            connections,
            new RejectingCoolifyClient(
                succeeds: true,
                beforeResult: _ =>
                {
                    if (revoke)
                    {
                        connection.Revoke(Now.AddMinutes(1));
                    }
                    else
                    {
                        connection.SetEnabled(false, Now.AddMinutes(1));
                    }

                    return Task.CompletedTask;
                }),
            new RecordingUnitOfWork(),
            new FixedClock(Now.AddMinutes(2)));

        var result = await handler.Handle(
            new ValidateCoolifyConnectionCommand(ConnectionId),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("coolify_credential_changed");
        await Assert.That(connection.LastValidationSucceeded).IsNull();
        await Assert.That(connection.LastSuccessfulValidationAt).IsNull();
    }

    [Test]
    public async Task Revoke_ClearsReferenceQueuesDeletionAndReplaysWithoutAnotherIntent()
    {
        var partner = PartnerAccount.Create(PartnerId, "Partner", Now);
        var connection = InfrastructureConnection.CreateCoolify(
            ConnectionId,
            PartnerId,
            new Uri("https://coolify.example"),
            "7",
            KnownGoodReference,
            [CoolifyTokenPermission.Read],
            Now);
        var connections = new StubConnectionRepository(connection);
        var unitOfWork = new RecordingUnitOfWork();
        var clock = new FixedClock(Now.AddMinutes(1));
        var intentFixture = CredentialFileIntentTestSupport.Create(unitOfWork, clock);
        var handler = new RevokeCoolifyConnectionCommandHandler(
            new ActivePartnerConnectionAccess(new StubPartnerRepository(partner), connections),
            connections,
            intentFixture.Coordinator,
            unitOfWork,
            clock);

        var first = await handler.Handle(
            new RevokeCoolifyConnectionCommand(ConnectionId),
            CancellationToken.None);
        var replay = await handler.Handle(
            new RevokeCoolifyConnectionCommand(ConnectionId),
            CancellationToken.None);

        await Assert.That(first.IsSuccess).IsTrue();
        await Assert.That(replay.IsSuccess).IsTrue();
        await Assert.That(connection.Status).IsEqualTo(InfrastructureConnectionStatus.Revoked);
        await Assert.That(connection.CredentialReference).IsNull();
        await Assert.That(intentFixture.Repository.Values).HasSingleItem();
        var cleanup = intentFixture.Repository.Values.Single();
        await Assert.That(cleanup.CredentialReference).IsEqualTo(KnownGoodReference);
        await Assert.That(cleanup.Purpose).IsEqualTo(CredentialFileIntentPurpose.Delete);
    }

    [Test]
    public async Task CreateConnection_RetryConstructsFreshEntityPerAttempt()
    {
        var partner = PartnerAccount.Create(PartnerId, "Partner", Now);
        var connections = new StubConnectionRepository();
        var credentialStore = new RecordingCredentialStore(
            new ConnectorCredentialReference(CandidateReference));
        var unitOfWork = new RecordingUnitOfWork { RetryNextTransaction = true };
        var clock = new FixedClock(Now);
        var intentFixture = CredentialFileIntentTestSupport.Create(unitOfWork, clock);
        unitOfWork.BeforeRetry = intentFixture.Repository.RestoreRemoved;
        var handler = new CreateCoolifyConnectionCommandHandler(
            new ActivePartnerConnectionAccess(new StubPartnerRepository(partner), connections),
            connections,
            credentialStore,
            intentFixture.Coordinator,
            new RejectingCoolifyClient(succeeds: true),
            unitOfWork,
            new FixedUuidGenerator(ConnectionId),
            clock);

        var result = await handler.Handle(
            new CreateCoolifyConnectionCommand(
                new Uri("https://coolify.example"),
                "7",
                [CoolifyTokenPermission.Read, CoolifyTokenPermission.Deploy],
                "replacement-token".AsMemory()),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(connections.Added).Count().IsEqualTo(2);
        await Assert.That(ReferenceEquals(connections.Added[0], connections.Added[1])).IsFalse();
        await Assert.That(connections.Added.Select(value => value.Id).Distinct()).HasSingleItem();
        await Assert.That(credentialStore.Revoked).IsEmpty();
    }

    [Test]
    public async Task CreateConnection_CommitUnknownDoesNotScheduleCandidateDeletion()
    {
        var partner = PartnerAccount.Create(PartnerId, "Partner", Now);
        var connections = new StubConnectionRepository();
        var credentialStore = new RecordingCredentialStore(
            new ConnectorCredentialReference(CandidateReference));
        var unitOfWork = new CommitUnknownAfterGenericUnitOfWork();
        var clock = new FixedClock(Now);
        var intents = CredentialFileIntentTestSupport.Create(unitOfWork, clock);
        var handler = new CreateCoolifyConnectionCommandHandler(
            new ActivePartnerConnectionAccess(new StubPartnerRepository(partner), connections),
            connections,
            credentialStore,
            intents.Coordinator,
            new RejectingCoolifyClient(succeeds: true),
            unitOfWork,
            new FixedUuidGenerator(ConnectionId),
            clock);

        Exception? observed = null;
        try
        {
            await handler.Handle(
                new CreateCoolifyConnectionCommand(
                    new Uri("https://coolify.example"),
                    "7",
                    [CoolifyTokenPermission.Read],
                    "replacement-token".AsMemory()),
                CancellationToken.None);
        }
        catch (Exception exception)
        {
            observed = exception;
        }

        await Assert.That(observed).IsTypeOf<TransactionCommitUnknownException>();
        await Assert.That(connections.Added).HasSingleItem();
        await Assert.That(intents.Repository.Values).IsEmpty();
        await Assert.That(credentialStore.Revoked).IsEmpty();
    }

    private sealed class StubPartnerRepository(PartnerAccount? active = null)
        : IPartnerAccountRepository
    {
        private PartnerAccount? _active = active;

        public int AddCount { get; private set; }

        public Task AcquireCapacityLockAsync(
            Guid partnerAccountId,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }

        public Task<PartnerAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(_active?.Id == id ? _active : null);

        public Task<PartnerAccount?> GetActiveAsync(CancellationToken cancellationToken) =>
            Task.FromResult(_active?.Status == AccountStatus.Active ? _active : null);

        public Task AddAsync(PartnerAccount partnerAccount, CancellationToken cancellationToken)
        {
            _active = partnerAccount;
            AddCount++;
            return Task.CompletedTask;
        }
    }

    private sealed class StubConnectionRepository(InfrastructureConnection? connection = null)
        : IInfrastructureConnectionRepository
    {
        public int ReloadCount { get; private set; }
        public List<InfrastructureConnection> Added { get; } = [];

        public Task<InfrastructureConnection?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken) =>
            Task.FromResult(connection?.Id == id ? connection : null);

        public Task<InfrastructureConnection?> ReloadAsync(
            Guid id,
            CancellationToken cancellationToken)
        {
            ReloadCount++;
            return GetByIdAsync(id, cancellationToken);
        }

        public Task<PaginatedResult<InfrastructureConnection>> ListAsync(
            IQuerySpecification<InfrastructureConnection> specification,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(
            InfrastructureConnection value,
            CancellationToken cancellationToken)
        {
            Added.Add(value);
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingCredentialStore(ConnectorCredentialReference candidate)
        : IConnectorCredentialStore
    {
        public List<string> Revoked { get; } = [];

        public ConnectorCredentialReference ReserveReference() => candidate;

        public Task StoreAsync(
            ConnectorCredentialReference reference,
            ReadOnlyMemory<char> credential,
            CancellationToken cancellationToken)
        {
            if (reference != candidate)
            {
                throw new InvalidOperationException("Unexpected reserved credential reference.");
            }

            return Task.CompletedTask;
        }

        public Task<ConnectorCredentialReference> StoreAsync(
            ReadOnlyMemory<char> credential,
            CancellationToken cancellationToken) =>
            Task.FromResult(candidate);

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
            Revoked.Add(reference.Value);
            return Task.CompletedTask;
        }
    }

    private sealed class RejectingCoolifyClient(
        bool succeeds = false,
        Func<CancellationToken, Task>? beforeResult = null) : ICoolifyClient
    {
        public async Task<CommandResult<CoolifyConnectionCapabilities>> ValidateConnectionAsync(
            Uri endpoint,
            string teamReference,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken)
        {
            if (beforeResult is not null)
            {
                await beforeResult(cancellationToken);
            }

            return succeeds
                ? CommandResult<CoolifyConnectionCapabilities>.Succeeded(
                    new CoolifyConnectionCapabilities(
                        "4.1.2",
                        CoolifyCapabilityNames.SnapshotVersion,
                        [CoolifyCapabilityNames.TeamRead, CoolifyCapabilityNames.ServicesRedeploy]))
                : CommandResult<CoolifyConnectionCapabilities>.Failed(
                    new ApplicationError(
                        "coolify_authentication_failed",
                        ApplicationErrorCategory.Authentication,
                        "Coolify rejected the connector credential."));
        }

        public Task<CommandResult<IReadOnlyList<CoolifyProjectSummary>>> ListProjectsAsync(
            Uri endpoint,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommandResult<IReadOnlyList<CoolifyEnvironmentSummary>>> ListEnvironmentsAsync(
            Uri endpoint,
            string projectUuid,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommandResult<IReadOnlyList<CoolifyServiceSummary>>> ListServicesAsync(
            Uri endpoint,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommandResult<IReadOnlyList<CoolifyRunningDeploymentSummary>>>
            ListRunningDeploymentsAsync(
                Uri endpoint,
                ConnectorCredentialReference credentialReference,
                CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommandResult<IReadOnlyList<CoolifyServerSummary>>> ListServersAsync(
            Uri endpoint,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommandResult<CoolifyResourceReference>> CreateProjectAsync(
            Uri endpoint,
            string name,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommandResult<CoolifyResourceReference>> CreateEnvironmentAsync(
            Uri endpoint,
            string projectUuid,
            string name,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommandResult<CoolifyResourceReference>> CreateServiceAsync(
            Uri endpoint,
            CoolifyServiceDefinition definition,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommandResult<CoolifyResourceReference>> UpdateServiceAsync(
            Uri endpoint,
            string serviceUuid,
            CoolifyServiceDefinition definition,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommandResult<bool>> UpdateServiceEnvironmentAsync(
            Uri endpoint,
            string serviceUuid,
            IReadOnlyList<CoolifyServiceEnvironmentVariable> variables,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommandResult<bool>> StartServiceAsync(
            Uri endpoint,
            string serviceUuid,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommandResult<bool>> RedeployServiceAsync(
            Uri endpoint,
            string serviceUuid,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommandResult<bool>> RestartServiceAsync(
            Uri endpoint,
            string serviceUuid,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommandResult<CoolifyServiceStateObservation>> ObserveServiceStateAsync(
            Uri endpoint,
            string serviceUuid,
            CoolifyServiceDefinition definition,
            IReadOnlyList<CoolifyServiceEnvironmentVariable> variables,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class RecordingUnitOfWork : IUnitOfWork
    {
        public int ExecutionCount { get; private set; }
        public bool RetryNextTransaction { get; init; }
        public Action? BeforeRetry { get; set; }

        public async Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken)
        {
            ExecutionCount++;
            await operation(cancellationToken);
        }

        public async Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken)
        {
            ExecutionCount++;
            var result = await operation(cancellationToken);
            if (!RetryNextTransaction)
            {
                return result;
            }

            BeforeRetry?.Invoke();
            return await operation(cancellationToken);
        }
    }

    private sealed class CommitUnknownAfterGenericUnitOfWork : IUnitOfWork
    {
        public Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken) => operation(cancellationToken);

        public async Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken)
        {
            await operation(cancellationToken);
            throw new TransactionCommitUnknownException(
                new IOException("simulated commit acknowledgement loss"));
        }
    }

    private sealed class FixedUuidGenerator(Guid value) : IUuidGenerator
    {
        public Guid New() => value;
    }

    private sealed class FixedClock(DateTimeOffset value) : IClock
    {
        public DateTimeOffset UtcNow => value;
    }

    private sealed class TwoCallerGate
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

    private sealed class SequencedTransactionGate
    {
        private readonly TaskCompletionSource _secondEntered =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _firstCompleted =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task RunAsync(
            bool first,
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken)
        {
            if (first)
            {
                await _secondEntered.Task.WaitAsync(cancellationToken);
                await operation(cancellationToken);
                _firstCompleted.TrySetResult();
                return;
            }

            _secondEntered.TrySetResult();
            await _firstCompleted.Task.WaitAsync(cancellationToken);
            await operation(cancellationToken);
        }
    }

    private sealed class SequencedUnitOfWork(SequencedTransactionGate gate, bool first)
        : IUnitOfWork
    {
        public Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken) =>
            gate.RunAsync(first, operation, cancellationToken);

        public Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
