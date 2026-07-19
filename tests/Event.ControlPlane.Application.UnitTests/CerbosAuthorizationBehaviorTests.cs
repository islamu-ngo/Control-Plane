// ABOUTME: Verifies centralized catalog-driven Cerbos authorization for protected MediatR requests.
// ABOUTME: Proves allow, deny, unavailable, not-found, and missing-contributor behavior without local fallback.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Behaviors;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Initialization;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Features.OperatorAuthority;
using Event.ControlPlane.Application.Features.Partners;
using Event.ControlPlane.Application.Webhooks;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class CerbosAuthorizationBehaviorTests
{
    [Test]
    public async Task ProtectedRequest_InvokesOneCatalogCheckAndAllowsHandler()
    {
        var client = new DecisionClient(CerbosDecisionOutcome.Allow);
        var behavior = new AuthorizationBehavior<GetCurrentPartnerAccountQuery, string>(
            Actor.Human(),
            client,
            []);

        string result = await behavior.Handle(
            new GetCurrentPartnerAccountQuery(),
            _ => Task.FromResult("handled"),
            CancellationToken.None);

        await Assert.That(result).IsEqualTo("handled");
        await Assert.That(client.Checks.Count).IsEqualTo(1);
        await Assert.That(client.Checks[0].Resource.Kind).IsEqualTo("partner_account");
        await Assert.That(client.Checks[0].Action.Value).IsEqualTo("read_self");
    }

    [Test]
    public async Task OperatorAuthorityQuery_UsesExistingOperatorSelfPolicyBoundary()
    {
        var client = new DecisionClient(CerbosDecisionOutcome.Allow);
        var behavior = new AuthorizationBehavior<GetOperatorAuthorityQuery, string>(
            Actor.Human(),
            client,
            []);

        string result = await behavior.Handle(
            new GetOperatorAuthorityQuery(),
            _ => Task.FromResult("handled"),
            CancellationToken.None);

        await Assert.That(result).IsEqualTo("handled");
        await Assert.That(client.Checks).HasSingleItem();
        await Assert.That(client.Checks[0].Resource.Kind).IsEqualTo("operator_account");
        await Assert.That(client.Checks[0].Action.Value).IsEqualTo("read_self");
    }

    [Test]
    [Arguments(CerbosDecisionOutcome.Deny, "authorization_denied", ApplicationErrorCategory.Authorization)]
    [Arguments(CerbosDecisionOutcome.Unavailable, "authorization_service_unavailable", ApplicationErrorCategory.Dependency)]
    public async Task NonAllowDecision_FailsClosedWithDistinctError(
        CerbosDecisionOutcome outcome,
        string expectedCode,
        ApplicationErrorCategory expectedCategory)
    {
        var client = new DecisionClient(outcome);
        var behavior = new AuthorizationBehavior<GetCurrentPartnerAccountQuery, string>(
            Actor.Human(),
            client,
            []);

        RequestAuthorizationException exception = await CaptureAsync(() => behavior.Handle(
            new GetCurrentPartnerAccountQuery(),
            _ => Task.FromResult("not-called"),
            CancellationToken.None));

        await Assert.That(exception.Error.Code).IsEqualTo(expectedCode);
        await Assert.That(exception.Error.Category).IsEqualTo(expectedCategory);
        await Assert.That(client.Checks.Count).IsEqualTo(1);
    }

    [Test]
    public async Task OwnerScopedResource_NotFoundSkipsCerbos()
    {
        var client = new DecisionClient(CerbosDecisionOutcome.Allow);
        var behavior = new AuthorizationBehavior<GetManagedEventInstanceQuery, string>(
            Actor.Human(),
            client,
            [new MissingInstanceContributor()]);

        RequestAuthorizationException exception = await CaptureAsync(() => behavior.Handle(
            new GetManagedEventInstanceQuery(Guid.CreateVersion7()),
            _ => Task.FromResult("not-called"),
            CancellationToken.None));

        await Assert.That(exception.Error.Category).IsEqualTo(ApplicationErrorCategory.NotFound);
        await Assert.That(client.Checks).IsEmpty();
    }

    [Test]
    public async Task RequiredResourceContributor_MissingFailsClosedWithoutCerbos()
    {
        var client = new DecisionClient(CerbosDecisionOutcome.Allow);
        var behavior = new AuthorizationBehavior<GetManagedEventInstanceQuery, string>(
            Actor.Human(),
            client,
            []);

        RequestAuthorizationException exception = await CaptureAsync(() => behavior.Handle(
            new GetManagedEventInstanceQuery(Guid.CreateVersion7()),
            _ => Task.FromResult("not-called"),
            CancellationToken.None));

        await Assert.That(exception.Error.Code).IsEqualTo("authorization_context_missing");
        await Assert.That(client.Checks).IsEmpty();
    }

    [Test]
    public async Task ClassificationActorKindMismatch_FailsBeforeContextCerbosAndHandler()
    {
        var client = new DecisionClient(CerbosDecisionOutcome.Allow);
        var contributor = new CountingContributor();
        var behavior = new AuthorizationBehavior<GetManagedEventInstanceQuery, string>(
            Actor.PartnerMachine(),
            client,
            [contributor]);
        var handlerCalls = 0;

        RequestAuthorizationException exception = await CaptureAsync(() => behavior.Handle(
            new GetManagedEventInstanceQuery(Guid.CreateVersion7()),
            _ =>
            {
                handlerCalls++;
                return Task.FromResult("not-called");
            },
            CancellationToken.None));

        await Assert.That(exception.Error.Code).IsEqualTo("authorization_actor_kind_invalid");
        await Assert.That(contributor.Calls).IsEqualTo(0);
        await Assert.That(client.Checks).IsEmpty();
        await Assert.That(handlerCalls).IsEqualTo(0);
    }

    [Test]
    public async Task MachineAndBootstrapClassifications_RejectEveryWrongActorKind()
    {
        await AssertActorKindRejectedAsync(
            new CreateWebhookPortalAccessCommand(),
            Actor.Human());
        await AssertActorKindRejectedAsync(
            new IssueBootstrapProofCommand("deployment-secret".AsMemory()),
            Actor.PartnerMachine());
        await AssertActorKindRejectedAsync(
            RegistrationRequest(),
            Actor.Human());
        await AssertActorKindRejectedAsync(
            new GetOperatorAuthorityQuery(),
            Actor.Unknown());
        await AssertActorKindRejectedAsync(
            new GetOperatorAuthorityQuery(),
            Actor.EventMachine());
        await AssertActorKindRejectedAsync(
            new GetOperatorAuthorityQuery(),
            Actor.Service());
    }

    [Test]
    public async Task UnclassifiedRequest_FailsClosedBeforeHandler()
    {
        var client = new DecisionClient(CerbosDecisionOutcome.Allow);
        var behavior = new AuthorizationBehavior<UnclassifiedRequest, string>(
            Actor.Human(),
            client,
            []);
        var handlerCalls = 0;

        RequestAuthorizationException exception = await CaptureAsync(() => behavior.Handle(
            new UnclassifiedRequest(),
            _ =>
            {
                handlerCalls++;
                return Task.FromResult("not-called");
            },
            CancellationToken.None));

        await Assert.That(exception.Error.Code).IsEqualTo("authorization_classification_missing");
        await Assert.That(client.Checks).IsEmpty();
        await Assert.That(handlerCalls).IsEqualTo(0);
    }

    private static async Task<RequestAuthorizationException> CaptureAsync(Func<Task<string>> action)
    {
        try
        {
            await action();
        }
        catch (RequestAuthorizationException exception)
        {
            return exception;
        }

        throw new InvalidOperationException("Expected authorization to fail.");
    }

    private static async Task AssertActorKindRejectedAsync<TRequest>(
        TRequest request,
        ICurrentActor actor)
        where TRequest : notnull
    {
        var client = new DecisionClient(CerbosDecisionOutcome.Allow);
        var behavior = new AuthorizationBehavior<TRequest, string>(actor, client, []);
        var handlerCalls = 0;

        RequestAuthorizationException exception = await CaptureAsync(() => behavior.Handle(
            request,
            _ =>
            {
                handlerCalls++;
                return Task.FromResult("not-called");
            },
            CancellationToken.None));

        await Assert.That(exception.Error.Code).IsEqualTo("authorization_actor_kind_invalid");
        await Assert.That(client.Checks).IsEmpty();
        await Assert.That(handlerCalls).IsEqualTo(0);
    }

    private static CompleteManagedInstanceRegistrationCommand RegistrationRequest() =>
        new(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            "registration-token",
            new string('a', 64),
            "1.0",
            "1.2.3",
            EventDeploymentMode.SingleTenant,
            new ManagedInstanceCredentialInput(
                "event-key",
                "event-secret",
                ["status:write"],
                DateTime.UtcNow.AddDays(1)),
            new ManagedInstanceCredentialInput(
                "control-key",
                "control-secret",
                ["management:read", "management:write"],
                DateTime.UtcNow.AddDays(1)));

    private sealed class DecisionClient(CerbosDecisionOutcome outcome) : ICerbosDecisionClient
    {
        public List<CerbosCheck> Checks { get; } = [];

        public Task<CerbosDecisionResult> CheckAsync(
            CerbosCheck check,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Checks.Add(check);
            return Task.FromResult(new CerbosDecisionResult(outcome));
        }

        public Task<CerbosBatchDecisionResult> CheckBatchAsync(
            CerbosBatchCheck check,
            CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Request authorization must use the single-check boundary.");
    }

    private sealed class MissingInstanceContributor
        : IAuthorizationResourceFactsContributor<GetManagedEventInstanceQuery>
    {
        public Task<CerbosResourceFacts?> LoadAsync(
            GetManagedEventInstanceQuery request,
            CancellationToken cancellationToken) =>
            Task.FromResult<CerbosResourceFacts?>(null);
    }

    private sealed class CountingContributor
        : IAuthorizationResourceFactsContributor<GetManagedEventInstanceQuery>
    {
        public int Calls { get; private set; }

        public Task<CerbosResourceFacts?> LoadAsync(
            GetManagedEventInstanceQuery request,
            CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<CerbosResourceFacts?>(new(request.ManagedEventInstanceId));
        }
    }

    private sealed record UnclassifiedRequest;

    private sealed class Actor : ICurrentActor
    {
        private Actor()
        {
        }

        public bool IsAuthenticated => true;
        public CurrentActorKind Kind => _kind;
        public string? Subject => "keycloak-subject";
        public Guid? PartnerAccountId => null;
        public IReadOnlySet<string> Roles { get; } = new HashSet<string>(["Administrator"], StringComparer.Ordinal);
        public IReadOnlySet<string> Scopes { get; } = new HashSet<string>(["control-plane.operator"], StringComparer.Ordinal);
        public Guid? SupportGrantId => null;
        public Guid? OperatorAccountId { get; } = Guid.CreateVersion7();
        public OperatorAccountStatus? OperatorStatus => OperatorAccountStatus.Active;

        public static Actor Human() => new();
        public static Actor Unknown() => new(CurrentActorKind.Unknown);
        public static Actor PartnerMachine() => new(CurrentActorKind.PartnerMachine);
        public static Actor EventMachine() => new(CurrentActorKind.EventMachine);
        public static Actor Service() => new(CurrentActorKind.Service);

        private readonly CurrentActorKind _kind = CurrentActorKind.HumanOperator;

        private Actor(CurrentActorKind kind) => _kind = kind;
    }
}
