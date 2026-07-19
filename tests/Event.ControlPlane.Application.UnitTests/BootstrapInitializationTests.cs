// ABOUTME: Verifies one-time Control Plane bootstrap proof issuance and first-owner closure.
// ABOUTME: Proves secrets stay external, proofs are hash-only and subject-bound, and claims are atomic.

using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Initialization;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class BootstrapInitializationTests
{
    private const string Subject = "bootstrap-subject";
    private const string DeploymentSecret = "deployment-secret-with-high-entropy";
    private static readonly DateTimeOffset Now =
        new(2026, 7, 14, 18, 0, 0, TimeSpan.Zero);
    private static readonly Guid OperatorId =
        Guid.Parse("01980f5b-a400-7000-8000-000000000001");

    [Test]
    public async Task Proof_IsSubjectBoundOneTimeAndExpiresAfterTenMinutes()
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes("proof"));
        var proof = BootstrapProof.CreateSha256(hash, Subject, Now, Now.AddMinutes(10));

        await Assert.That(proof.TryConsume(hash, "other-subject", Now.AddMinutes(1)))
            .IsEqualTo(BootstrapProofConsumptionResult.Invalid);
        await Assert.That(proof.TryConsume(hash, Subject, Now.AddMinutes(10)))
            .IsEqualTo(BootstrapProofConsumptionResult.Expired);
        await Assert.That(proof.ConsumedAt).IsNull();

        var consumable = BootstrapProof.CreateSha256(hash, Subject, Now, Now.AddMinutes(10));
        await Assert.That(consumable.TryConsume(hash, Subject, Now.AddMinutes(1)))
            .IsEqualTo(BootstrapProofConsumptionResult.Succeeded);
        await Assert.That(consumable.TryConsume(hash, Subject, Now.AddMinutes(2)))
            .IsEqualTo(BootstrapProofConsumptionResult.Consumed);
    }

    [Test]
    public async Task IssueProof_VerifiesExternalSecretAndPersistsOnlyHash()
    {
        var fixture = CreateFixture();

        var rejected = await fixture.Service.IssueProofAsync(
            "wrong-secret".AsMemory(),
            CancellationToken.None);
        var issued = await fixture.Service.IssueProofAsync(
            DeploymentSecret.AsMemory(),
            CancellationToken.None);

        await Assert.That(rejected.Status).IsEqualTo(BootstrapProofIssueStatus.InvalidSecret);
        await Assert.That(rejected.Proof).IsNull();
        await Assert.That(issued.Status).IsEqualTo(BootstrapProofIssueStatus.Issued);
        await Assert.That(issued.Proof!.Length).IsEqualTo(64);
        await Assert.That(issued.ExpiresAt).IsEqualTo(Now.AddMinutes(10));
        await Assert.That(fixture.Proofs.Proofs).HasSingleItem();
        await Assert.That(fixture.Proofs.Proofs[0].Subject).IsEqualTo(Subject);
        await Assert.That(Convert.ToHexString(fixture.Proofs.Proofs[0].ProofHash))
            .IsNotEqualTo(issued.Proof);
        await Assert.That(fixture.Secrets.ReadCount).IsEqualTo(2);
    }

    [Test]
    public async Task ClaimFirstOwner_ConsumesProofActivatesPendingOperatorAndClosesAtomically()
    {
        var fixture = CreateFixture();
        var issued = await fixture.Service.IssueProofAsync(
            DeploymentSecret.AsMemory(),
            CancellationToken.None);

        var claimed = await fixture.Service.ClaimFirstOwnerAsync(
            issued.Proof!.AsMemory(),
            CancellationToken.None);
        var replay = await fixture.Service.ClaimFirstOwnerAsync(
            issued.Proof.AsMemory(),
            CancellationToken.None);

        await Assert.That(claimed.Status).IsEqualTo(BootstrapClaimStatus.Claimed);
        await Assert.That(replay.Status).IsEqualTo(BootstrapClaimStatus.AlreadyClaimed);
        await Assert.That(fixture.Operator.Status).IsEqualTo(OperatorAccountStatus.Active);
        await Assert.That(fixture.Operator.RoleAssignments.Select(value => value.Role))
            .IsEquivalentTo([OperatorRole.Owner]);
        await Assert.That(fixture.Initialization.IsClosed).IsTrue();
        await Assert.That(fixture.Initialization.ClosedByOperatorAccountId).IsEqualTo(OperatorId);
        await Assert.That(fixture.Proofs.Proofs[0].ConsumedAt).IsEqualTo(Now);
        await Assert.That(fixture.UnitOfWork.TransactionCount).IsEqualTo(3);
    }

    [Test]
    public async Task ClosedInitialization_RejectsIssuanceWithoutReadingDeploymentSecret()
    {
        var fixture = CreateFixture(closed: true);

        var result = await fixture.Service.IssueProofAsync(
            DeploymentSecret.AsMemory(),
            CancellationToken.None);

        await Assert.That(result.Status).IsEqualTo(BootstrapProofIssueStatus.Closed);
        await Assert.That(fixture.Secrets.ReadCount).IsEqualTo(0);
        await Assert.That(fixture.Proofs.Proofs).IsEmpty();
    }

    [Test]
    public async Task InitializationStatus_ReflectsPermanentClosure()
    {
        var open = CreateFixture();
        var closed = CreateFixture(closed: true);

        await Assert.That(await open.Service.IsOpenAsync(CancellationToken.None)).IsTrue();
        await Assert.That(await closed.Service.IsOpenAsync(CancellationToken.None)).IsFalse();
    }

    [Test]
    public async Task DeploymentSecret_RotatesOnlyWhileInitializationIsOpen()
    {
        var open = CreateFixture();
        var closed = CreateFixture(closed: true);

        var rotated = await open.Service.RotateDeploymentSecretAsync(
            DeploymentSecret.AsMemory(),
            "replacement-deployment-secret-with-high-entropy".AsMemory(),
            CancellationToken.None);
        var replay = await open.Service.RotateDeploymentSecretAsync(
            DeploymentSecret.AsMemory(),
            "replacement-deployment-secret-with-high-entropy".AsMemory(),
            CancellationToken.None);
        var rejected = await closed.Service.RotateDeploymentSecretAsync(
            DeploymentSecret.AsMemory(),
            "another-replacement-deployment-secret".AsMemory(),
            CancellationToken.None);

        await Assert.That(rotated).IsEqualTo(BootstrapSecretRotationStatus.Rotated);
        await Assert.That(replay).IsEqualTo(BootstrapSecretRotationStatus.Rotated);
        await Assert.That(open.Secrets.Secret).IsEqualTo(
            "replacement-deployment-secret-with-high-entropy");
        await Assert.That(open.Secrets.RotateCount).IsEqualTo(1);
        await Assert.That(rejected).IsEqualTo(BootstrapSecretRotationStatus.Closed);
        await Assert.That(closed.Secrets.ReadCount).IsEqualTo(0);
        await Assert.That(closed.Secrets.RotateCount).IsEqualTo(0);
    }

    [Test]
    public async Task UnauthenticatedActor_CannotUseDeploymentSecretAsLogin()
    {
        var fixture = CreateFixture(authenticated: false);

        await Assert.That(async () => await fixture.Service.IssueProofAsync(
                DeploymentSecret.AsMemory(),
                CancellationToken.None))
            .Throws<UnauthorizedAccessException>();
        await Assert.That(fixture.Secrets.ReadCount).IsEqualTo(0);
    }

    private static Fixture CreateFixture(bool authenticated = true, bool closed = false)
    {
        var initialization = ControlPlaneInitialization.CreateOpen(Now.AddMinutes(-1));
        var account = OperatorAccount.EnrollPending(OperatorId, Subject, Now.AddMinutes(-1));
        if (closed)
        {
            account.Activate([OperatorRole.Owner], Now);
            initialization.Close(OperatorId, Now);
        }

        var initializationRepository = new InitializationRepository(initialization);
        var operators = new OperatorRepository(account);
        var proofs = new ProofRepository();
        var secrets = new DeploymentSecretStore();
        var unitOfWork = new RecordingUnitOfWork();
        var clock = new FixedClock();
        var credentialIntents = CredentialFileIntentTestSupport.Create(unitOfWork, clock);
        var actor = new BootstrapActor(authenticated, account);
        var service = new ControlPlaneBootstrapService(
            actor,
            initializationRepository,
            operators,
            proofs,
            secrets,
            credentialIntents.Coordinator,
            unitOfWork,
            clock);
        return new Fixture(
            service,
            initialization,
            account,
            proofs,
            secrets,
            unitOfWork);
    }

    private sealed class BootstrapActor(bool authenticated, OperatorAccount account) : ICurrentActor
    {
        public bool IsAuthenticated => authenticated;
        public CurrentActorKind Kind => CurrentActorKind.HumanOperator;
        public string? Subject => authenticated ? account.KeycloakSubject : null;
        public Guid? PartnerAccountId => null;
        public IReadOnlySet<string> Roles { get; } = new HashSet<string>();
        public IReadOnlySet<string> Scopes { get; } = new HashSet<string> { "control-plane.operator" };
        public Guid? SupportGrantId => null;
        public Guid? OperatorAccountId => authenticated ? account.Id : null;
        public OperatorAccountStatus? OperatorStatus => authenticated ? account.Status : null;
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
        public List<BootstrapProof> Proofs { get; } = [];

        public Task<BootstrapProof?> GetByHashForUpdateAsync(
            byte[] proofHash,
            CancellationToken cancellationToken) =>
            Task.FromResult(Proofs.SingleOrDefault(proof =>
                CryptographicOperations.FixedTimeEquals(proof.ProofHash, proofHash)));

        public Task AddAsync(BootstrapProof proof, CancellationToken cancellationToken)
        {
            Proofs.Add(proof);
            return Task.CompletedTask;
        }
    }

    private sealed class DeploymentSecretStore : IDeploymentBootstrapSecretStore
    {
        private static readonly DeploymentBootstrapCredentialReference CandidateReference =
            new("deployment-bootstrap:01980f5ba40070008000000000000002");
        private readonly Dictionary<string, string> _secrets = new(StringComparer.Ordinal)
        {
            [ControlPlaneInitialization.InitialDeploymentSecretCredentialReference] = DeploymentSecret
        };

        public string Secret { get; private set; } = DeploymentSecret;
        public int ReadCount { get; private set; }
        public int RotateCount { get; private set; }

        public DeploymentBootstrapCredentialReference ReserveReference() => CandidateReference;

        public Task<TResult> UseAsync<TResult>(
            DeploymentBootstrapCredentialReference reference,
            UseCredentialAsync<TResult> useSecret,
            CancellationToken cancellationToken)
        {
            ReadCount++;
            return useSecret(_secrets[reference.Value].AsMemory(), cancellationToken);
        }

        public Task<TResult> UseAsync<TResult>(
            UseCredentialAsync<TResult> useSecret,
            CancellationToken cancellationToken)
        {
            ReadCount++;
            return useSecret(Secret.AsMemory(), cancellationToken);
        }

        public Task RotateAsync(
            ReadOnlyMemory<char> replacement,
            CancellationToken cancellationToken)
        {
            RotateCount++;
            Secret = new string(replacement.Span);
            return Task.CompletedTask;
        }

        public Task StoreAsync(
            DeploymentBootstrapCredentialReference reference,
            ReadOnlyMemory<char> replacement,
            CancellationToken cancellationToken)
        {
            RotateCount++;
            Secret = new string(replacement.Span);
            _secrets.Add(reference.Value, Secret);
            return Task.CompletedTask;
        }

        public Task RevokeAsync(
            DeploymentBootstrapCredentialReference reference,
            CancellationToken cancellationToken)
        {
            _secrets.Remove(reference.Value);
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingUnitOfWork : IUnitOfWork
    {
        public int TransactionCount { get; private set; }

        public Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken)
        {
            TransactionCount++;
            return operation(cancellationToken);
        }

        public Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken)
        {
            TransactionCount++;
            return operation(cancellationToken);
        }
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }

    private sealed record Fixture(
        ControlPlaneBootstrapService Service,
        ControlPlaneInitialization Initialization,
        OperatorAccount Operator,
        ProofRepository Proofs,
        DeploymentSecretStore Secrets,
        RecordingUnitOfWork UnitOfWork);
}
