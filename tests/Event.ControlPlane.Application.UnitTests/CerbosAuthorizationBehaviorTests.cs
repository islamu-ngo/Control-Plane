// ABOUTME: Verifies centralized catalog-driven Cerbos authorization for protected MediatR requests.
// ABOUTME: Proves allow, deny, unavailable, not-found, and missing-contributor behavior without local fallback.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Behaviors;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Features.Partners;
using Event.ControlPlane.Domain.Accounts;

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

    private sealed class Actor : ICurrentActor
    {
        private Actor()
        {
        }

        public bool IsAuthenticated => true;
        public CurrentActorKind Kind => CurrentActorKind.HumanOperator;
        public string? Subject => "keycloak-subject";
        public Guid? PartnerAccountId => null;
        public IReadOnlySet<string> Roles { get; } = new HashSet<string>(["Administrator"], StringComparer.Ordinal);
        public IReadOnlySet<string> Scopes { get; } = new HashSet<string>(["control-plane.operator"], StringComparer.Ordinal);
        public Guid? SupportGrantId => null;
        public Guid? OperatorAccountId { get; } = Guid.CreateVersion7();
        public OperatorAccountStatus? OperatorStatus => OperatorAccountStatus.Active;

        public static Actor Human() => new();
    }
}
