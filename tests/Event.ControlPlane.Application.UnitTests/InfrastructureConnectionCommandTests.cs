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
    public async Task FailedRotation_RevokesOnlyCandidateAndNeverStartsTransaction()
    {
        var partner = PartnerAccount.Create(PartnerId, "Partner", Now);
        var connection = InfrastructureConnection.CreateCoolify(
            ConnectionId,
            PartnerId,
            new Uri("https://coolify.example"),
            "7",
            "known-good-reference",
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
            new ConnectorCredentialReference("candidate-reference"));
        var unitOfWork = new RecordingUnitOfWork();
        var handler = new RotateCoolifyCredentialCommandHandler(
            new ActivePartnerConnectionAccess(partnerRepository, connectionRepository),
            credentialStore,
            new RejectingCoolifyClient(),
            unitOfWork,
            new FixedClock(Now.AddMinutes(2)),
            NullLogger<RotateCoolifyCredentialCommandHandler>.Instance);

        var result = await handler.Handle(
            new RotateCoolifyCredentialCommand(
                ConnectionId,
                [CoolifyTokenPermission.Read, CoolifyTokenPermission.Deploy],
                "replacement-token".AsMemory()),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("coolify_authentication_failed");
        await Assert.That(unitOfWork.ExecutionCount).IsEqualTo(0);
        await Assert.That(connection.CredentialReference).IsEqualTo("known-good-reference");
        await Assert.That(connection.LastValidationSucceeded).IsTrue();
        await Assert.That(connection.LastSuccessfulValidationAt).IsEqualTo(Now.AddMinutes(1));
        await Assert.That(connection.Capabilities).IsEquivalentTo(
            [CoolifyCapabilityNames.TeamRead, CoolifyCapabilityNames.ServicesRedeploy]);
        await Assert.That(credentialStore.Revoked).IsEquivalentTo(["candidate-reference"]);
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

    private sealed class StubConnectionRepository(InfrastructureConnection connection)
        : IInfrastructureConnectionRepository
    {
        public Task<InfrastructureConnection?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken) =>
            Task.FromResult(connection.Id == id ? connection : null);

        public Task<PaginatedResult<InfrastructureConnection>> ListAsync(
            IQuerySpecification<InfrastructureConnection> specification,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(
            InfrastructureConnection value,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class RecordingCredentialStore(ConnectorCredentialReference candidate)
        : IConnectorCredentialStore
    {
        public List<string> Revoked { get; } = [];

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

    private sealed class RejectingCoolifyClient : ICoolifyClient
    {
        public Task<CommandResult<CoolifyConnectionCapabilities>> ValidateConnectionAsync(
            Uri endpoint,
            string teamReference,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) =>
            Task.FromResult(CommandResult<CoolifyConnectionCapabilities>.Failed(
                new ApplicationError(
                    "coolify_authentication_failed",
                    ApplicationErrorCategory.Authentication,
                    "Coolify rejected the connector credential.")));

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
            return await operation(cancellationToken);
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
}
