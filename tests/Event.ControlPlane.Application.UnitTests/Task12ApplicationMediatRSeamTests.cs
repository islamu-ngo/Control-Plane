// ABOUTME: Proves Task 12 authority and initialization operations are discoverable through MediatR.
// ABOUTME: Preserves bootstrap one-time behavior while keeping plaintext credentials out of request diagnostics.

using Event.ControlPlane.Application;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Initialization;
using Event.ControlPlane.Application.Features.OperatorAuthority;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class Task12ApplicationMediatRSeamTests
{
    private const string Subject = "task-12-bootstrap-subject";
    private const string DeploymentSecret = "task-12-deployment-secret";
    private const string ReplacementSecret = "task-12-replacement-secret";
    private static readonly DateTimeOffset Now =
        new(2026, 7, 16, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid OperatorId =
        Guid.Parse("01981d9f-5c00-7000-8000-000000000012");

    [Test]
    public async Task FiveOperations_HaveExactlyOneDiscoveredMediatRHandler()
    {
        var services = new ServiceCollection();
        services.AddControlPlaneApplication();
        Type[] handlerContracts =
        [
            typeof(IRequestHandler<GetOperatorAuthorityQuery, OperatorAuthorityView>),
            typeof(IRequestHandler<GetControlPlaneInitializationQuery, bool>),
            typeof(IRequestHandler<IssueBootstrapProofCommand, BootstrapProofIssueResult>),
            typeof(IRequestHandler<ClaimFirstOwnerCommand, BootstrapClaimResult>),
            typeof(IRequestHandler<RotateBootstrapSecretCommand, BootstrapSecretRotationStatus>)
        ];

        foreach (var handlerContract in handlerContracts)
        {
            await Assert.That(services.Count(descriptor => descriptor.ServiceType == handlerContract))
                .IsEqualTo(1);
        }
    }

    [Test]
    public async Task AuthorityQuery_ProjectsOnlyNormalizedApplicationRoles()
    {
        (OperatorRole Role, bool IsInstanceAdmin)[] cases =
        [
            (OperatorRole.Owner, true),
            (OperatorRole.Administrator, true),
            (OperatorRole.Auditor, false)
        ];

        foreach (var testCase in cases)
        {
            var handler = new GetOperatorAuthorityQueryHandler(
                new Actor(new HashSet<string> { testCase.Role.ToString() }));
            var authority = await handler.Handle(
                new GetOperatorAuthorityQuery(),
                CancellationToken.None);

            await Assert.That(authority.IsInstanceAdmin).IsEqualTo(testCase.IsInstanceAdmin);
            await Assert.That(authority.AdminTenantIds).IsEmpty();
            await Assert.That(authority.AdminOrganizationIds).IsEmpty();
        }
    }

    [Test]
    public async Task InitializationRequests_DelegateOneTimeCeremonyAndRedactSecrets()
    {
        var fixture = CreateFixture();
        var handler = new ControlPlaneInitializationHandler(fixture.Service);
        var issue = new IssueBootstrapProofCommand(DeploymentSecret.AsMemory());
        var rotate = new RotateBootstrapSecretCommand(
            DeploymentSecret.AsMemory(),
            ReplacementSecret.AsMemory());

        await Assert.That(await handler.Handle(
                new GetControlPlaneInitializationQuery(),
                CancellationToken.None))
            .IsTrue();
        await Assert.That(issue.ToString()).DoesNotContain(DeploymentSecret);
        await Assert.That(rotate.ToString()).DoesNotContain(DeploymentSecret);
        await Assert.That(rotate.ToString()).DoesNotContain(ReplacementSecret);

        var issued = await handler.Handle(issue, CancellationToken.None);
        var rotated = await handler.Handle(rotate, CancellationToken.None);
        var plaintextProof = issued.Proof!;
        var claim = new ClaimFirstOwnerCommand(plaintextProof.AsMemory());
        await Assert.That(claim.ToString()).DoesNotContain(plaintextProof);
        var claimed = await handler.Handle(claim, CancellationToken.None);
        var replay = await handler.Handle(claim, CancellationToken.None);

        await Assert.That(issued.Status).IsEqualTo(BootstrapProofIssueStatus.Issued);
        await Assert.That(rotated).IsEqualTo(BootstrapSecretRotationStatus.Rotated);
        await Assert.That(fixture.Secrets.Secret).IsEqualTo(ReplacementSecret);
        await Assert.That(claimed.Status).IsEqualTo(BootstrapClaimStatus.Claimed);
        await Assert.That(replay.Status).IsEqualTo(BootstrapClaimStatus.AlreadyClaimed);
        await Assert.That(fixture.Operator.IsOwner).IsTrue();
        await Assert.That(fixture.Initialization.IsClosed).IsTrue();
        await Assert.That(await handler.Handle(
                new GetControlPlaneInitializationQuery(),
                CancellationToken.None))
            .IsFalse();
    }

    private static Fixture CreateFixture()
    {
        var initialization = ControlPlaneInitialization.CreateOpen(Now.AddMinutes(-1));
        var account = OperatorAccount.EnrollPending(OperatorId, Subject, Now.AddMinutes(-1));
        var initializationRepository = new InitializationRepository(initialization);
        var operators = new OperatorRepository(account);
        var proofs = new ProofRepository();
        var secrets = new DeploymentSecretStore();
        var unitOfWork = new RecordingUnitOfWork();
        var clock = new FixedClock();
        var credentialIntents = CredentialFileIntentTestSupport.Create(unitOfWork, clock);
        var service = new ControlPlaneBootstrapService(
            new Actor(new HashSet<string>(), account),
            initializationRepository,
            operators,
            proofs,
            secrets,
            credentialIntents.Coordinator,
            unitOfWork,
            clock);
        return new Fixture(service, initialization, account, secrets);
    }

    private sealed class Actor(
        IReadOnlySet<string> roles,
        OperatorAccount? account = null) : ICurrentActor
    {
        public bool IsAuthenticated => true;
        public CurrentActorKind Kind => CurrentActorKind.HumanOperator;
        public string? Subject => account?.KeycloakSubject ?? Task12ApplicationMediatRSeamTests.Subject;
        public Guid? PartnerAccountId => null;
        public IReadOnlySet<string> Roles { get; } = roles;
        public IReadOnlySet<string> Scopes { get; } = new HashSet<string>();
        public Guid? SupportGrantId => null;
        public Guid? OperatorAccountId => account?.Id ?? OperatorId;
        public OperatorAccountStatus? OperatorStatus => account?.Status ?? OperatorAccountStatus.Active;
    }

    private sealed class InitializationRepository(ControlPlaneInitialization initialization)
        : IControlPlaneInitializationRepository
    {
        public Task<ControlPlaneInitialization?> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult<ControlPlaneInitialization?>(initialization);

        public Task<ControlPlaneInitialization> GetForUpdateAsync(CancellationToken cancellationToken) =>
            Task.FromResult(initialization);
    }

    private sealed class OperatorRepository(OperatorAccount account) : IOperatorAccountRepository
    {
        public Task AcquireSubjectLockAsync(string keycloakSubject, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<OperatorAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<OperatorAccount?>(id == account.Id ? account : null);

        public Task<OperatorAccount?> GetByKeycloakSubjectAsync(
            string keycloakSubject,
            CancellationToken cancellationToken) =>
            Task.FromResult<OperatorAccount?>(
                keycloakSubject == account.KeycloakSubject ? account : null);

        public Task<bool> HasActiveOwnerAsync(CancellationToken cancellationToken) =>
            Task.FromResult(account.IsOwner);

        public Task<bool> HasActiveOwnerOtherThanAsync(
            Guid operatorAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<PaginatedResult<OperatorAccount>> ListAsync(
            IQuerySpecification<OperatorAccount> specification,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task AddAsync(OperatorAccount operatorAccount, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class ProofRepository : IBootstrapProofRepository
    {
        private readonly List<BootstrapProof> _proofs = [];

        public Task<BootstrapProof?> GetByHashForUpdateAsync(
            byte[] proofHash,
            CancellationToken cancellationToken) =>
            Task.FromResult(_proofs.SingleOrDefault(proof =>
                System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                    proof.ProofHash,
                    proofHash)));

        public Task AddAsync(BootstrapProof proof, CancellationToken cancellationToken)
        {
            _proofs.Add(proof);
            return Task.CompletedTask;
        }
    }

    private sealed class DeploymentSecretStore : IDeploymentBootstrapSecretStore
    {
        private static readonly DeploymentBootstrapCredentialReference CandidateReference =
            new("deployment-bootstrap:01980f69ac0070008000000000000001");
        private readonly Dictionary<string, string> _secrets = new(StringComparer.Ordinal)
        {
            [ControlPlaneInitialization.InitialDeploymentSecretCredentialReference] = DeploymentSecret
        };

        public string Secret { get; private set; } = DeploymentSecret;

        public DeploymentBootstrapCredentialReference ReserveReference() => CandidateReference;

        public Task<TResult> UseAsync<TResult>(
            DeploymentBootstrapCredentialReference reference,
            UseCredentialAsync<TResult> useSecret,
            CancellationToken cancellationToken) =>
            useSecret(_secrets[reference.Value].AsMemory(), cancellationToken);

        public Task<TResult> UseAsync<TResult>(
            UseCredentialAsync<TResult> useSecret,
            CancellationToken cancellationToken) =>
            useSecret(Secret.AsMemory(), cancellationToken);

        public Task RotateAsync(
            ReadOnlyMemory<char> replacement,
            CancellationToken cancellationToken)
        {
            Secret = new string(replacement.Span);
            return Task.CompletedTask;
        }

        public Task StoreAsync(
            DeploymentBootstrapCredentialReference reference,
            ReadOnlyMemory<char> replacement,
            CancellationToken cancellationToken)
        {
            Secret = new string(replacement.Span);
            _secrets.Add(reference.Value, Secret);
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingUnitOfWork : IUnitOfWork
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

    private sealed record Fixture(
        ControlPlaneBootstrapService Service,
        ControlPlaneInitialization Initialization,
        OperatorAccount Operator,
        DeploymentSecretStore Secrets);
}
