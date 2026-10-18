// ABOUTME: Locks typed fail-closed Cerbos authorization for all initialization requests.
// ABOUTME: Proves denied and unavailable decisions stop handlers with open-state resource facts.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Behaviors;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Initialization;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Registration;
using System.Reflection;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class FinalSecurityAuthorizationTests
{
    private static readonly DateTimeOffset Now =
        DateTimeOffset.Parse("2026-07-16T12:00:00Z");

    [Test]
    public async Task InitializationRequests_HaveExactlyOneTypedStatusClassification()
    {
        Type[] requestTypes =
        [
            typeof(GetControlPlaneInitializationQuery),
            typeof(IssueBootstrapProofCommand),
            typeof(ClaimFirstOwnerCommand),
            typeof(RotateBootstrapSecretCommand)
        ];

        foreach (Type requestType in requestTypes)
        {
            ControlPlaneAuthorizationCatalogEntry[] entries = ControlPlaneAuthorizationCatalog.Entries
                .Where(entry => entry.RequestType == requestType)
                .ToArray();

            await Assert.That(entries).HasSingleItem();
            await Assert.That(typeof(IAuthorizedRequest).IsAssignableFrom(requestType)).IsTrue();
            await Assert.That(entries[0].Classification)
                .IsEqualTo(ControlPlaneAuthorizationClassification.BootstrapHuman);
            await Assert.That(entries[0].ResourceAttributes)
                .IsEqualTo(ControlPlaneResourceAttributes.Status);
        }

        await Assert.That(ControlPlaneAuthorizationCatalog.Entries.Any(entry =>
                entry.RequestType is null
                && entry.Operation.StartsWith("initialization.", StringComparison.Ordinal)))
            .IsFalse();
    }

    [Test]
    [Arguments(CerbosDecisionOutcome.Deny, "authorization_denied", ApplicationErrorCategory.Authorization)]
    [Arguments(CerbosDecisionOutcome.Unavailable, "authorization_service_unavailable", ApplicationErrorCategory.Dependency)]
    public async Task InitializationNonAllow_ChecksOnceAndNeverCallsHandler(
        CerbosDecisionOutcome outcome,
        string expectedCode,
        ApplicationErrorCategory expectedCategory)
    {
        await AssertBlockedAsync(
            new GetControlPlaneInitializationQuery(),
            true,
            outcome,
            expectedCode,
            expectedCategory,
            "read");
        await AssertBlockedAsync(
            new IssueBootstrapProofCommand("deployment-secret".AsMemory()),
            new BootstrapProofIssueResult(BootstrapProofIssueStatus.Issued),
            outcome,
            expectedCode,
            expectedCategory,
            "issue_proof");
        await AssertBlockedAsync(
            new ClaimFirstOwnerCommand("proof".AsMemory()),
            new BootstrapClaimResult(BootstrapClaimStatus.Claimed),
            outcome,
            expectedCode,
            expectedCategory,
            "claim_first_owner");
        await AssertBlockedAsync(
            new RotateBootstrapSecretCommand("current-secret".AsMemory(), "replacement-secret".AsMemory()),
            BootstrapSecretRotationStatus.Rotated,
            outcome,
            expectedCode,
            expectedCategory,
            "rotate_secret");
    }

    [Test]
    public async Task ResourceResolver_UsesPersistedChallengeIdentityInsteadOfRetryAttemptId()
    {
        Guid challengeId = Guid.Parse("01983000-0000-7000-8000-000000000011");
        Guid managedInstanceId = Guid.Parse("01983000-0000-7000-8000-000000000012");
        Guid registrationAttemptId = Guid.Parse("01983000-0000-7000-8000-000000000013");
        RegistrationChallenge challenge = RegistrationChallenge.CreateSha256(
            challengeId,
            null,
            managedInstanceId,
            new byte[RegistrationChallenge.ChallengeHashLength],
            RegistrationChallenge.MaximumAttempts,
            Now,
            Now.AddMinutes(15));
        var challenges = new ChallengeRepository(challenge);
        AuthorizationResourceFactsResolver resolver = Resolver(
            new RegistrationActor(challengeId),
            new InitializationRepository(ControlPlaneInitialization.CreateOpen(Now)),
            challenges);
        var request = new CompleteManagedInstanceRegistrationCommand(
            managedInstanceId,
            registrationAttemptId,
            Guid.Parse("01983000-0000-7000-8000-000000000014"),
            "registration-token",
            new string('a', 64),
            "1.0",
            "1.2.3",
            EventDeploymentMode.SingleTenant,
            new ManagedInstanceCredentialInput("event", "secret", ["status:write"], Now.AddDays(1).UtcDateTime),
            new ManagedInstanceCredentialInput("control", "secret", ["management:read", "management:write"], Now.AddDays(1).UtcDateTime));

        CerbosResourceFacts? facts = await resolver.LoadAsync(request, CancellationToken.None);

        await Assert.That(facts?.ResourceId).IsEqualTo(managedInstanceId);
        await Assert.That(challenges.RequestedIds).IsEquivalentTo([challengeId]);
        await Assert.That(challenges.RequestedIds).DoesNotContain(registrationAttemptId);
    }

    [Test]
    public async Task ResourceResolver_EmitsPersistedInitializationStatusForEveryRequest()
    {
        ControlPlaneInitialization state = ControlPlaneInitialization.CreateOpen(Now);
        var initialization = new InitializationRepository(state);
        AuthorizationResourceFactsResolver resolver = Resolver(
            new BootstrapActor(),
            initialization,
            new ChallengeRepository(null));
        object[] requests =
        [
            new GetControlPlaneInitializationQuery(),
            new IssueBootstrapProofCommand("deployment-secret".AsMemory()),
            new ClaimFirstOwnerCommand("proof".AsMemory()),
            new RotateBootstrapSecretCommand("current-secret".AsMemory(), "replacement-secret".AsMemory())
        ];

        foreach (object request in requests)
        {
            CerbosResourceFacts? facts = await resolver.LoadAsync(request, CancellationToken.None);
            await Assert.That(facts?.Status).IsEqualTo("open");
        }

        state.Close(Guid.Parse("01983000-0000-7000-8000-000000000001"), Now.AddMinutes(1));
        CerbosResourceFacts? closed = await resolver.LoadAsync(
            new GetControlPlaneInitializationQuery(),
            CancellationToken.None);
        await Assert.That(closed?.Status).IsEqualTo("closed");
    }

    private static AuthorizationResourceFactsResolver Resolver(
        ICurrentActor actor,
        IControlPlaneInitializationRepository initialization,
        IRegistrationChallengeRepository challenges) =>
        new(
            actor,
            Unused<IPartnerAccountRepository>(),
            Unused<IOperatorAccountRepository>(),
            Unused<ICustomerAccountRepository>(),
            Unused<IInfrastructureConnectionRepository>(),
            Unused<IEventDeploymentRepository>(),
            Unused<IEventDeploymentRevisionRepository>(),
            Unused<IManagedEventInstanceRepository>(),
            Unused<ICustomerProvisioningProfileRevisionRepository>(),
            Unused<IClientOnboardingOrderRepository>(),
            Unused<IManagedTenantBindingRepository>(),
            Unused<IProvisioningOperationRepository>(),
            initialization,
            challenges,
            Unused<ISupportGrantRepository>(),
            Unused<IOutboundWebhookPublicationRepository>());

    private static T Unused<T>() where T : class =>
        DispatchProxy.Create<T, UnusedDependencyProxy>();

    private static async Task AssertBlockedAsync<TRequest, TResponse>(
        TRequest request,
        TResponse response,
        CerbosDecisionOutcome outcome,
        string expectedCode,
        ApplicationErrorCategory expectedCategory,
        string expectedAction)
        where TRequest : notnull
    {
        var client = new DecisionClient(outcome);
        var handlerCalls = 0;
        var behavior = new AuthorizationBehavior<TRequest, TResponse>(
            new BootstrapActor(),
            client,
            [new OpenStatusContributor<TRequest>()]);

        RequestAuthorizationException exception = await CaptureAsync(() => behavior.Handle(
            request,
            _ =>
            {
                handlerCalls++;
                return Task.FromResult(response);
            },
            CancellationToken.None));

        await Assert.That(exception.Error.Code).IsEqualTo(expectedCode);
        await Assert.That(exception.Error.Category).IsEqualTo(expectedCategory);
        await Assert.That(handlerCalls).IsEqualTo(0);
        await Assert.That(client.Checks).HasSingleItem();
        await Assert.That(client.Checks[0].Action.Value).IsEqualTo(expectedAction);
        await Assert.That(client.Checks[0].Resource.Kind).IsEqualTo("control_plane_initialization");
        await Assert.That(client.Checks[0].Resource.Attributes.Strings["status"]).IsEqualTo("open");
    }

    private static async Task<RequestAuthorizationException> CaptureAsync<TResponse>(
        Func<Task<TResponse>> action)
    {
        try
        {
            await action();
        }
        catch (RequestAuthorizationException exception)
        {
            return exception;
        }

        throw new InvalidOperationException("Expected initialization authorization to fail closed.");
    }

    private sealed class OpenStatusContributor<TRequest>
        : IAuthorizationResourceFactsContributor<TRequest>
    {
        public Task<CerbosResourceFacts?> LoadAsync(
            TRequest request,
            CancellationToken cancellationToken) =>
            Task.FromResult<CerbosResourceFacts?>(new(Status: "open"));
    }

    private sealed class DecisionClient(CerbosDecisionOutcome outcome) : ICerbosDecisionClient
    {
        public List<CerbosCheck> Checks { get; } = [];

        public Task<CerbosDecisionResult> CheckAsync(
            CerbosCheck check,
            CancellationToken cancellationToken)
        {
            Checks.Add(check);
            return Task.FromResult(new CerbosDecisionResult(outcome));
        }

        public Task<CerbosBatchDecisionResult> CheckBatchAsync(
            CerbosBatchCheck check,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class BootstrapActor : ICurrentActor
    {
        public bool IsAuthenticated => true;
        public CurrentActorKind Kind => CurrentActorKind.HumanOperator;
        public string Subject => "bootstrap-subject";
        public Guid? PartnerAccountId => null;
        public IReadOnlySet<string> Roles { get; } = new HashSet<string>(StringComparer.Ordinal);
        public IReadOnlySet<string> Scopes { get; } = new HashSet<string>(["control-plane.operator"], StringComparer.Ordinal);
        public Guid? SupportGrantId => null;
        public Guid? OperatorAccountId { get; } = Guid.Parse("01983000-0000-7000-8000-000000000001");
        public OperatorAccountStatus? OperatorStatus => OperatorAccountStatus.Pending;
    }

    private sealed class RegistrationActor(Guid challengeId) : ICurrentActor
    {
        public bool IsAuthenticated => true;
        public CurrentActorKind Kind => CurrentActorKind.RegistrationChallenge;
        public string Subject => $"registration-challenge:{challengeId:D}";
        public Guid? PartnerAccountId => null;
        public IReadOnlySet<string> Roles { get; } = new HashSet<string>(StringComparer.Ordinal);
        public IReadOnlySet<string> Scopes { get; } = new HashSet<string>(StringComparer.Ordinal);
        public Guid? SupportGrantId => null;
        public Guid? RegistrationChallengeId => challengeId;
    }

    private sealed class ChallengeRepository(RegistrationChallenge? challenge)
        : IRegistrationChallengeRepository
    {
        public List<Guid> RequestedIds { get; } = [];

        public Task<RegistrationChallenge?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        {
            RequestedIds.Add(id);
            return Task.FromResult(challenge?.Id == id ? challenge : null);
        }

        public Task<RegistrationChallenge?> GetActiveByInstanceIdAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken) =>
            Task.FromResult<RegistrationChallenge?>(null);

        public Task AddAsync(RegistrationChallenge value, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class InitializationRepository(ControlPlaneInitialization state)
        : IControlPlaneInitializationRepository
    {
        public Task<ControlPlaneInitialization?> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult<ControlPlaneInitialization?>(state);

        public Task<ControlPlaneInitialization> GetForUpdateAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}

public class UnusedDependencyProxy : DispatchProxy
{
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        throw new NotSupportedException(targetMethod?.Name);
}
