// ABOUTME: Verifies bounded deduplicated Cerbos authorization for HAL mutation candidates.
// ABOUTME: Proves allowed materialization and fail-closed unavailable handling through one batch boundary.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Domain.Accounts;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class CerbosHalAuthorizationTests
{
    [Test]
    public async Task DuplicateCandidates_UseOneBatchCheckAndPreserveAllowedCandidates()
    {
        ControlPlaneAuthorizationCatalogEntry entry = Entry("update", "customer_account");
        var candidate = new CerbosHalAuthorizationCandidate(
            entry,
            new CerbosResourceFacts(
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                Guid.CreateVersion7()));
        var client = new BatchClient(CerbosDecisionOutcome.Allow);
        var service = new CerbosHalAuthorizationService(Actor.Human(), client);

        CerbosHalAuthorizationResult result = await service.AuthorizeAsync(
            [candidate, candidate],
            CancellationToken.None);

        await Assert.That(result.IsUnavailable).IsFalse();
        await Assert.That(result.AllowedCandidates).Contains(candidate);
        await Assert.That(client.Batches.Count).IsEqualTo(1);
        await Assert.That(client.Batches[0].Items.Count).IsEqualTo(1);
    }

    [Test]
    public async Task MixedDecisions_ReturnOnlyAllowedCandidates()
    {
        var allowed = new CerbosHalAuthorizationCandidate(
            Entry("update", "customer_account"),
            new CerbosResourceFacts(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7()));
        var denied = new CerbosHalAuthorizationCandidate(
            Entry("archive", "customer_account"),
            new CerbosResourceFacts(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7()));
        var client = new BatchClient(CerbosDecisionOutcome.Allow, CerbosDecisionOutcome.Deny);
        var service = new CerbosHalAuthorizationService(Actor.Human(), client);

        CerbosHalAuthorizationResult result = await service.AuthorizeAsync(
            [allowed, denied],
            CancellationToken.None);

        await Assert.That(result.IsUnavailable).IsFalse();
        await Assert.That(result.AllowedCandidates).Contains(allowed);
        await Assert.That(result.AllowedCandidates).DoesNotContain(denied);
    }

    [Test]
    public async Task AnyUnavailableDecision_FailsClosedWithoutAllowedCandidates()
    {
        var candidate = new CerbosHalAuthorizationCandidate(
            Entry("update", "customer_account"),
            new CerbosResourceFacts(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7()));
        var service = new CerbosHalAuthorizationService(
            Actor.Human(),
            new BatchClient(CerbosDecisionOutcome.Unavailable));

        CerbosHalAuthorizationResult result = await service.AuthorizeAsync(
            [candidate],
            CancellationToken.None);

        await Assert.That(result.IsUnavailable).IsTrue();
        await Assert.That(result.AllowedCandidates).IsEmpty();
    }

    private static ControlPlaneAuthorizationCatalogEntry Entry(string action, string resourceKind) =>
        new(
            $"test.{action}",
            null,
            resourceKind,
            action,
            ControlPlaneAuthorizationClassification.HumanOperator,
            ControlPlanePrincipalAttributes.Authenticated
            | ControlPlanePrincipalAttributes.Subject
            | ControlPlanePrincipalAttributes.OperatorAccountId
            | ControlPlanePrincipalAttributes.OperatorStatus
            | ControlPlanePrincipalAttributes.OperatorRoles
            | ControlPlanePrincipalAttributes.Scopes,
            ControlPlaneResourceAttributes.ResourceId
            | ControlPlaneResourceAttributes.PartnerAccountId
            | ControlPlaneResourceAttributes.CustomerAccountId,
            action);

    private sealed class BatchClient(params CerbosDecisionOutcome[] outcomes) : ICerbosDecisionClient
    {
        public List<CerbosBatchCheck> Batches { get; } = [];

        public Task<CerbosDecisionResult> CheckAsync(
            CerbosCheck check,
            CancellationToken cancellationToken) =>
            throw new InvalidOperationException("HAL authorization must use the batch boundary.");

        public Task<CerbosBatchDecisionResult> CheckBatchAsync(
            CerbosBatchCheck check,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Batches.Add(check);
            CerbosBatchDecision[] items = check.Items
                .Select((item, index) => new CerbosBatchDecision(
                    item.CorrelationId,
                    outcomes[Math.Min(index, outcomes.Length - 1)]))
                .ToArray();
            return Task.FromResult(new CerbosBatchDecisionResult(items));
        }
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
