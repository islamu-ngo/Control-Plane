// ABOUTME: Verifies the provider-named Application authorization anti-corruption contracts.
// ABOUTME: Locks single and batch checks plus distinct allow, deny, and unavailable results.

using Event.ControlPlane.Application.Authorization;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class CerbosAuthorizationContractTests
{
    [Test]
    public async Task SingleAndBatchChecks_UsePrivatePrincipalResourceAndActionPrimitives()
    {
        var attributes = new CerbosAttributeSet(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["status"] = "Active"
            },
            new Dictionary<string, bool>(StringComparer.Ordinal)
            {
                ["authenticated"] = true
            },
            new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
            {
                ["scopes"] = ["control-plane.operator"]
            });
        var principal = new CerbosPrincipal("operator-1", ["Owner"], attributes);
        var resource = new CerbosResource("operator_account", "operator-2", attributes);
        var action = new CerbosAction("disable");
        var check = new CerbosCheck(principal, resource, action);
        var batch = new CerbosBatchCheck(
            principal,
            [new CerbosBatchCheckItem("candidate-1", resource, action)]);

        await Assert.That(check.Principal).IsSameReferenceAs(principal);
        await Assert.That(check.Resource).IsSameReferenceAs(resource);
        await Assert.That(check.Action).IsEqualTo(action);
        await Assert.That(batch.Items.Count).IsEqualTo(1);
        await Assert.That(batch.Items[0].CorrelationId).IsEqualTo("candidate-1");
    }

    [Test]
    public async Task Decisions_DistinguishAllowDenyAndUnavailableForSingleAndBatchResults()
    {
        CerbosDecisionOutcome[] outcomes = Enum.GetValues<CerbosDecisionOutcome>();
        var batch = new CerbosBatchDecisionResult(
            outcomes
                .Select((outcome, index) => new CerbosBatchDecision($"candidate-{index}", outcome))
                .ToArray());

        await Assert.That(outcomes).IsEquivalentTo(
            [
                CerbosDecisionOutcome.Allow,
                CerbosDecisionOutcome.Deny,
                CerbosDecisionOutcome.Unavailable
            ]);
        await Assert.That(new CerbosDecisionResult(CerbosDecisionOutcome.Allow).Outcome)
            .IsEqualTo(CerbosDecisionOutcome.Allow);
        await Assert.That(batch.Decisions.Select(decision => decision.Outcome))
            .IsEquivalentTo(outcomes);
    }

    [Test]
    public async Task DecisionClient_ExposesOnlySingleAndBatchChecks()
    {
        string[] methods = typeof(ICerbosDecisionClient)
            .GetMethods()
            .Select(method => method.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();

        await Assert.That(methods).IsEquivalentTo(["CheckAsync", "CheckBatchAsync"]);
    }
}
