// ABOUTME: Verifies the sole runtime Cerbos adapter maps private checks and fails closed on transport failure.
// ABOUTME: Covers correlated batching, bounded timeout, cancellation, and SDK request isolation.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Infrastructure.Authorization;

namespace Event.ControlPlane.Infrastructure.IntegrationTests;

public sealed class CerbosDecisionClientTests
{
    [Test]
    public async Task SingleAndBatchChecks_MapCorrelatedAllowAndDenyOutcomes()
    {
        var options = new CerbosOptions
        {
            Endpoint = "http://127.0.0.1:3593",
            PolicyBundleVersion = "20260715_1",
            RequestTimeout = TimeSpan.FromSeconds(1)
        };
        var client = new CerbosDecisionClient(
            options,
            (check, _) => Task.FromResult<IReadOnlyDictionary<string, bool>>(
                check.Items.ToDictionary(
                    item => item.CorrelationId,
                    item => item.Action.Value == "read",
                    StringComparer.Ordinal)));
        CerbosPrincipal principal = Principal();
        CerbosResource resource = Resource();

        CerbosDecisionResult single = await client.CheckAsync(
            new CerbosCheck(principal, resource, new CerbosAction("read")),
            CancellationToken.None);
        CerbosBatchDecisionResult batch = await client.CheckBatchAsync(
            new CerbosBatchCheck(
                principal,
                [
                    new CerbosBatchCheckItem("allow", resource, new CerbosAction("read")),
                    new CerbosBatchCheckItem("deny", resource, new CerbosAction("update"))
                ]),
            CancellationToken.None);

        await Assert.That(single.Outcome).IsEqualTo(CerbosDecisionOutcome.Allow);
        await Assert.That(batch.Decisions.Single(item => item.CorrelationId == "allow").Outcome)
            .IsEqualTo(CerbosDecisionOutcome.Allow);
        await Assert.That(batch.Decisions.Single(item => item.CorrelationId == "deny").Outcome)
            .IsEqualTo(CerbosDecisionOutcome.Deny);
    }

    [Test]
    public async Task TransportFailureAndTimeout_ReturnUnavailableNeverAllow()
    {
        var options = new CerbosOptions
        {
            Endpoint = "http://127.0.0.1:3593",
            PolicyBundleVersion = "20260715_1",
            RequestTimeout = TimeSpan.FromMilliseconds(20)
        };
        var failed = new CerbosDecisionClient(
            options,
            (_, _) => throw new HttpRequestException("provider unavailable"));
        var timedOut = new CerbosDecisionClient(
            options,
            async (_, cancellationToken) =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return new Dictionary<string, bool>();
            });
        var check = new CerbosCheck(Principal(), Resource(), new CerbosAction("read"));

        CerbosDecisionResult failure = await failed.CheckAsync(check, CancellationToken.None);
        CerbosDecisionResult timeout = await timedOut.CheckAsync(check, CancellationToken.None);

        await Assert.That(failure.Outcome).IsEqualTo(CerbosDecisionOutcome.Unavailable);
        await Assert.That(timeout.Outcome).IsEqualTo(CerbosDecisionOutcome.Unavailable);
    }

    [Test]
    public async Task SdkRequest_ContainsOnlyPrivatePrincipalResourceAndActionValues()
    {
        var batch = new CerbosBatchCheck(
            Principal(),
            [new CerbosBatchCheckItem("one", Resource(), new CerbosAction("read"))]);

        var request = CerbosDecisionClient.BuildRequest(batch, "20260715_1").ToCheckResourcesRequest();

        await Assert.That(request.Principal.Id).IsEqualTo("operator-subject");
        await Assert.That(request.Principal.Roles).IsEquivalentTo(["Auditor"]);
        await Assert.That(request.Principal.Attr["authenticated"].BoolValue).IsTrue();
        await Assert.That(request.Resources.Count).IsEqualTo(1);
        await Assert.That(request.Resources[0].Resource.Kind).IsEqualTo("managed_event_instance");
        await Assert.That(request.Resources[0].Resource.Id)
            .IsEqualTo("managed_event_instance:resource-id");
        await Assert.That(request.Resources[0].Resource.PolicyVersion).IsEqualTo("20260715_1");
        await Assert.That(request.Resources[0].Actions).IsEquivalentTo(["read"]);
    }

    [Test]
    public async Task SdkRequest_DistinguishesTheSameIdAcrossResourceKinds()
    {
        CerbosResource instance = Resource();
        var customer = new CerbosResource("customer_account", instance.Id, instance.Attributes);
        var batch = new CerbosBatchCheck(
            Principal(),
            [
                new CerbosBatchCheckItem("instance", instance, new CerbosAction("read")),
                new CerbosBatchCheckItem("customer", customer, new CerbosAction("read"))
            ]);

        var request = CerbosDecisionClient.BuildRequest(batch, "20260715_1").ToCheckResourcesRequest();

        await Assert.That(request.Resources.Select(item => item.Resource.Id))
            .IsEquivalentTo(["managed_event_instance:resource-id", "customer_account:resource-id"]);
    }

    [Test]
    public async Task SdkRequest_MergesCompatibleFactsForActionsOnTheSameResource()
    {
        CerbosResource first = Resource();
        var second = new CerbosResource(
            first.Kind,
            first.Id,
            new CerbosAttributeSet(
                new Dictionary<string, string> { ["partner_account_id"] = "partner-id" },
                new Dictionary<string, bool>(),
                new Dictionary<string, IReadOnlyList<string>>()));
        var batch = new CerbosBatchCheck(
            Principal(),
            [
                new CerbosBatchCheckItem("read", first, new CerbosAction("read")),
                new CerbosBatchCheckItem("update", second, new CerbosAction("update"))
            ]);

        var request = CerbosDecisionClient.BuildRequest(batch, "20260715_1").ToCheckResourcesRequest();

        await Assert.That(request.Resources).HasSingleItem();
        await Assert.That(request.Resources[0].Resource.Attr["status"].StringValue).IsEqualTo("active");
        await Assert.That(request.Resources[0].Resource.Attr["partner_account_id"].StringValue)
            .IsEqualTo("partner-id");
    }

    private static CerbosPrincipal Principal() =>
        new(
            "operator-subject",
            ["Auditor"],
            new CerbosAttributeSet(
                new Dictionary<string, string> { ["subject"] = "operator-subject" },
                new Dictionary<string, bool> { ["authenticated"] = true },
                new Dictionary<string, IReadOnlyList<string>>
                {
                    ["scopes"] = new[] { "control-plane.operator" }
                }));

    private static CerbosResource Resource() =>
        new(
            "managed_event_instance",
            "resource-id",
            new CerbosAttributeSet(
                new Dictionary<string, string> { ["status"] = "active" },
                new Dictionary<string, bool>(),
                new Dictionary<string, IReadOnlyList<string>>()));
}
