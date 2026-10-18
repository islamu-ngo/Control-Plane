// ABOUTME: Derives the UI relation ledger from every routable Control Plane page source.
// ABOUTME: Makes relation ownership and dispatch behavior an exact executable contract.

using System.Text.RegularExpressions;
using Event.ControlPlane.Client.Contracts;

namespace Event.ControlPlane.Blazor;

public sealed partial class ControlPlaneHalRelationLedgerTests
{
    internal static readonly HalScenario[] CurrentBaseline =
    [
        new("Connections/ControlPlaneConnectionsPage|Create", ControlPlaneLinkRelations.Create, "POST", "/api/infrastructure-connections/coolify"),
        new("Connections/ControlPlaneConnectionsPage|Disable", ControlPlaneLinkRelations.Disable, "POST", "/api/infrastructure-connections/coolify/01980b25-6400-7000-8000-000000000501/disable"),
        new("Connections/ControlPlaneConnectionsPage|ProjectEnvironments", ControlPlaneLinkRelations.ProjectEnvironments, "GET", "/api/infrastructure-connections/coolify/01980b25-6400-7000-8000-000000000501/projects/{projectUuid}/environments", true),
        new("Connections/ControlPlaneConnectionsPage|Projects", ControlPlaneLinkRelations.Projects, "GET", "/api/infrastructure-connections/coolify/01980b25-6400-7000-8000-000000000501/projects"),
        new("Connections/ControlPlaneConnectionsPage|Revoke", ControlPlaneLinkRelations.Revoke, "POST", "/api/infrastructure-connections/coolify/01980b25-6400-7000-8000-000000000501/revoke"),
        new("Connections/ControlPlaneConnectionsPage|RotateCredential", ControlPlaneLinkRelations.RotateCredential, "POST", "/api/infrastructure-connections/coolify/01980b25-6400-7000-8000-000000000501/rotate-credential"),
        new("Connections/ControlPlaneConnectionsPage|RunningDeployments", ControlPlaneLinkRelations.RunningDeployments, "GET", "/api/infrastructure-connections/coolify/01980b25-6400-7000-8000-000000000501/running-deployments"),
        new("Connections/ControlPlaneConnectionsPage|Servers", ControlPlaneLinkRelations.Servers, "GET", "/api/infrastructure-connections/coolify/01980b25-6400-7000-8000-000000000501/servers"),
        new("Connections/ControlPlaneConnectionsPage|Services", ControlPlaneLinkRelations.Services, "GET", "/api/infrastructure-connections/coolify/01980b25-6400-7000-8000-000000000501/services"),
        new("Connections/ControlPlaneConnectionsPage|Validate", ControlPlaneLinkRelations.Validate, "POST", "/api/infrastructure-connections/coolify/01980b25-6400-7000-8000-000000000501/validate"),
        new("Customers/ControlPlaneCustomerDetailPage|Archive", ControlPlaneLinkRelations.Archive, "POST", "/api/customers/01980b25-6400-7000-8000-000000000502/archive"),
        new("Customers/ControlPlaneCustomerDetailPage|Restore", ControlPlaneLinkRelations.Restore, "POST", "/api/customers/01980b25-6400-7000-8000-000000000502/restore"),
        new("Customers/ControlPlaneCustomerDetailPage|Update", ControlPlaneLinkRelations.Update, "PUT", "/api/customers/01980b25-6400-7000-8000-000000000502"),
        new("Customers/ControlPlaneCustomersPage|Create", ControlPlaneLinkRelations.Create, "POST", "/api/customers"),
        new("Deployments/ControlPlaneDeploymentsPage|Approve", ControlPlaneLinkRelations.Approve, "POST", "/api/event-deployments/01980b25-6400-7000-8000-000000000503/revisions/7/approve"),
        new("Deployments/ControlPlaneDeploymentsPage|Cancel", ControlPlaneLinkRelations.Cancel, "POST", "/api/operations/01980b25-6400-7000-8000-000000000504/cancel"),
        new("Deployments/ControlPlaneDeploymentsPage|CreatePreview", ControlPlaneLinkRelations.CreatePreview, "POST", "/api/event-deployments/preview"),
        new("Deployments/ControlPlaneDeploymentsPage|LatestOperation", ControlPlaneLinkRelations.LatestOperation, "GET", "/api/event-deployments/01980b25-6400-7000-8000-000000000503/operations/latest"),
        new("Deployments/ControlPlaneDeploymentsPage|LatestRevision", ControlPlaneLinkRelations.LatestRevision, "GET", "/api/event-deployments/01980b25-6400-7000-8000-000000000503/revisions/latest"),
        new("Deployments/ControlPlaneDeploymentsPage|Preview", ControlPlaneLinkRelations.Preview, "POST", "/api/event-deployments/01980b25-6400-7000-8000-000000000503/preview"),
        new("Deployments/ControlPlaneDeploymentsPage|Provision", ControlPlaneLinkRelations.Provision, "POST", "/api/event-deployments/01980b25-6400-7000-8000-000000000503/revisions/7/provision"),
        new("Deployments/ControlPlaneDeploymentsPage|Self", ControlPlaneLinkRelations.Self, "GET", "/api/operations/01980b25-6400-7000-8000-000000000504"),
        new("Fleet/ControlPlaneFleetPage|Bootstrap", ControlPlaneLinkRelations.Bootstrap, "POST", "/api/partners/bootstrap"),
        new("Fleet/ControlPlaneFleetPage|UpdateCapacity", ControlPlaneLinkRelations.UpdateCapacity, "POST", "/api/partners/capacity-policy"),
        new("Overview/ControlPlaneOverviewPage|IssueRegistrationChallenge", ControlPlaneLinkRelations.IssueRegistrationChallenge, "POST", "/api/managed-event-instances/01980b25-6400-7000-8000-000000000505/registration-challenges"),
        new("Overview/ControlPlaneOverviewPage|Redeploy", ControlPlaneLinkRelations.Redeploy, "POST", "/api/managed-event-instances/01980b25-6400-7000-8000-000000000505/redeploy"),
        new("Overview/ControlPlaneOverviewPage|RefreshStatus", ControlPlaneLinkRelations.RefreshStatus, "POST", "/api/managed-event-instances/01980b25-6400-7000-8000-000000000505/status:refresh"),
        new("Overview/ControlPlaneOverviewPage|Restart", ControlPlaneLinkRelations.Restart, "POST", "/api/managed-event-instances/01980b25-6400-7000-8000-000000000505/restart"),
        new("Overview/ControlPlaneOverviewPage|RunningDeployments", ControlPlaneLinkRelations.RunningDeployments, "GET", "/api/infrastructure-connections/coolify/01980b25-6400-7000-8000-000000000501/running-deployments"),
        new("Overview/ControlPlaneOverviewPage|Servers", ControlPlaneLinkRelations.Servers, "GET", "/api/infrastructure-connections/coolify/01980b25-6400-7000-8000-000000000501/servers"),
        new("Webhooks/ControlPlaneWebhookPublicationsPage|Resolve", ControlPlaneLinkRelations.Resolve, "POST", "/api/webhooks/publications/01980b25-6400-7000-8000-000000000506/resolve"),
        new("Webhooks/ControlPlaneWebhookPublicationsPage|Retry", ControlPlaneLinkRelations.Retry, "POST", "/api/webhooks/publications/01980b25-6400-7000-8000-000000000506/retry")
    ];

    [Test]
    public async Task RoutablePageRelationLedger_ExactlyMatchesTheOwnedRelationBaseline()
    {
        string pagesRoot = Path.Combine(
            FindRepositoryRoot(),
            "src/Event.ControlPlane.Client/Pages");
        string[] discovered = Directory
            .EnumerateFiles(pagesRoot, "*.razor", SearchOption.AllDirectories)
            .Where(path => File.ReadAllText(path).Contains("@page ", StringComparison.Ordinal))
            .SelectMany(path => RelationPattern().Matches(File.ReadAllText(path)).Select(match =>
                $"{Path.GetRelativePath(pagesRoot, path)[..^".razor".Length].Replace(Path.DirectorySeparatorChar, '/')}|{match.Groups[1].Value}"))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        await Assert.That(discovered).IsEquivalentTo(
            CurrentBaseline.Select(scenario => scenario.Pair));

        await Assert.That(discovered).DoesNotContain(item =>
            item.Contains("..", StringComparison.Ordinal)
            || item.Contains('\\', StringComparison.Ordinal));
    }

    [Test]
    public async Task EveryRelationOwningPage_RoutesActionsThroughTheSharedDispatchGuard()
    {
        string pagesRoot = Path.Combine(
            FindRepositoryRoot(),
            "src/Event.ControlPlane.Client/Pages");

        foreach (string relativePage in CurrentBaseline
                     .Select(scenario => $"{scenario.Pair.Split('|')[0]}.razor")
                     .Distinct(StringComparer.Ordinal))
        {
            string source = await File.ReadAllTextAsync(Path.Combine(pagesRoot, relativePage));
            await Assert.That(source).Contains("ControlPlaneHal.DispatchAsync(");
            await Assert.That(source).Contains("ControlPlanePageHalTargets.");
            await Assert.That(source).DoesNotContain("\"/api/");
            await Assert.That(source).DoesNotContain("new ControlPlaneHalTarget");
            await Assert.That(source).DoesNotContain("target.Relation");
            await Assert.That(source).DoesNotContain("target.Method");
            await Assert.That(source).DoesNotContain("target.Href");
            await Assert.That(source).DoesNotContain("target.Templated");
            await Assert.That(HttpMethodLiteralPattern().IsMatch(source)).IsFalse();
        }
    }

    [Test]
    public async Task CurrentRelationLedger_ExactlyMatchesProductionPageTargets()
    {
        string pagesRoot = Path.Combine(
            FindRepositoryRoot(),
            "src/Event.ControlPlane.Client/Pages");
        foreach (HalScenario scenario in CurrentBaseline)
        {
            ControlPlaneHalTarget? target = ResolveProductionTarget(scenario);
            string page = scenario.Pair.Split('|')[0];
            string source = await File.ReadAllTextAsync(Path.Combine(pagesRoot, $"{page}.razor"));

            await Assert.That(target).IsNotNull();
            await Assert.That(target).IsEqualTo(new ControlPlaneHalTarget(
                scenario.Relation,
                scenario.Method,
                scenario.Href,
                scenario.Templated));
            await Assert.That(source).Contains(
                $"ControlPlanePageHalTargets.{ExpectedFactory(scenario)}(");
        }
    }

    [Test]
    public async Task CurrentRelationLedger_RejectsAbsentStaleWrongMethodAndWrongTemplateLinks()
    {
        foreach (HalScenario scenario in CurrentBaseline)
        {
            ControlPlaneHalTarget target = ResolveProductionTarget(scenario)!;
            var valid = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
            {
                [target.Relation] = new(target.Href, target.Method, Templated: target.Templated)
            };
            var stale = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
            {
                [target.Relation] = new(
                    $"{target.Href}/stale",
                    target.Method,
                    Templated: target.Templated)
            };
            var wrongMethod = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
            {
                [target.Relation] = new(
                    target.Href,
                    target.Method == "GET" ? "POST" : "GET",
                    Templated: target.Templated)
            };
            var wrongTemplate = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
            {
                [target.Relation] = new(
                    target.Href,
                    target.Method,
                    Templated: !target.Templated)
            };

            await Assert.That(ControlPlaneHal.HasLink(valid, target)).IsTrue();
            await Assert.That(ControlPlaneHal.HasLink(ControlPlaneHal.EmptyLinks, target)).IsFalse();
            await Assert.That(ControlPlaneHal.HasLink(stale, target)).IsFalse();
            await Assert.That(ControlPlaneHal.HasLink(wrongMethod, target)).IsFalse();
            await Assert.That(ControlPlaneHal.HasLink(wrongTemplate, target)).IsFalse();
        }
    }

    [Test]
    public async Task CurrentRelationLedger_GuardsAndPropagatesEveryDispatchOutcome()
    {
        foreach (HalScenario scenario in CurrentBaseline)
        {
            ControlPlaneHalTarget target = ResolveProductionTarget(scenario)!;
            var valid = Resource(target, target.Href);
            var stale = Resource(target, $"{target.Href}/stale");
            int calls = 0;

            Task<ControlPlaneResult<string>> Result(ControlPlaneResultKind kind)
            {
                calls++;
                return Task.FromResult(kind == ControlPlaneResultKind.Success
                    ? ControlPlaneResult.Success("accepted")
                    : ControlPlaneResult.Failure<string>(
                        kind,
                        new ControlPlaneProblem(kind.ToString(), "Dispatch outcome.")));
            }

            ControlPlaneResult<string>? absent = await ControlPlaneHal.DispatchAsync(
                new TestHalResource(ControlPlaneHal.EmptyLinks),
                target,
                busy: false,
                () => Result(ControlPlaneResultKind.Success));
            ControlPlaneResult<string>? staleResult = await ControlPlaneHal.DispatchAsync(
                stale,
                target,
                busy: false,
                () => Result(ControlPlaneResultKind.Success));
            ControlPlaneResult<string>? busy = await ControlPlaneHal.DispatchAsync(
                valid,
                target,
                busy: true,
                () => Result(ControlPlaneResultKind.Success));

            await Assert.That(absent).IsNull();
            await Assert.That(staleResult).IsNull();
            await Assert.That(busy).IsNull();
            await Assert.That(calls).IsEqualTo(0);

            ControlPlaneResult<string>? success = await ControlPlaneHal.DispatchAsync(
                valid,
                target,
                busy: false,
                () => Result(ControlPlaneResultKind.Success));
            ControlPlaneResult<string>? conflict = await ControlPlaneHal.DispatchAsync(
                valid,
                target,
                busy: false,
                () => Result(ControlPlaneResultKind.Conflict));
            ControlPlaneResult<string>? failure = await ControlPlaneHal.DispatchAsync(
                valid,
                target,
                busy: false,
                () => Result(ControlPlaneResultKind.Failed));

            await Assert.That(success?.Kind).IsEqualTo(ControlPlaneResultKind.Success);
            await Assert.That(conflict?.Kind).IsEqualTo(ControlPlaneResultKind.Conflict);
            await Assert.That(failure?.Kind).IsEqualTo(ControlPlaneResultKind.Failed);
            await Assert.That(calls).IsEqualTo(3);
        }
    }

    private static TestHalResource Resource(ControlPlaneHalTarget target, string href) =>
        new(new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            [target.Relation] = new(href, target.Method, Templated: target.Templated)
        });

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null
               && !File.Exists(Path.Combine(directory.FullName, "Event.ControlPlane.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new DirectoryNotFoundException("Could not locate Event.ControlPlane.slnx.");
    }

    [GeneratedRegex(@"ControlPlaneLinkRelations\.([A-Za-z0-9_]+)")]
    private static partial Regex RelationPattern();

    [GeneratedRegex("\\\"(?:GET|POST|PUT|PATCH|DELETE)\\\"")]
    private static partial Regex HttpMethodLiteralPattern();

    internal static ControlPlaneHalTarget? ResolveProductionTarget(HalScenario scenario)
    {
        var connectionId = Guid.Parse("01980b25-6400-7000-8000-000000000501");
        var customerId = Guid.Parse("01980b25-6400-7000-8000-000000000502");
        var deploymentId = Guid.Parse("01980b25-6400-7000-8000-000000000503");
        var operationId = Guid.Parse("01980b25-6400-7000-8000-000000000504");
        var instanceId = Guid.Parse("01980b25-6400-7000-8000-000000000505");
        var publicationId = Guid.Parse("01980b25-6400-7000-8000-000000000506");

        if (scenario.Pair.StartsWith("Connections/", StringComparison.Ordinal))
        {
            return scenario.Relation == ControlPlaneLinkRelations.Create
                ? ControlPlanePageHalTargets.ConnectionsCollection(scenario.Relation)
                : ControlPlanePageHalTargets.Connection(connectionId, scenario.Relation);
        }

        if (scenario.Pair.StartsWith("Customers/ControlPlaneCustomersPage", StringComparison.Ordinal))
        {
            return ControlPlanePageHalTargets.CustomersCollection(scenario.Relation);
        }

        if (scenario.Pair.StartsWith("Customers/", StringComparison.Ordinal))
        {
            return ControlPlanePageHalTargets.Customer(customerId, scenario.Relation);
        }

        if (scenario.Pair.StartsWith("Deployments/", StringComparison.Ordinal))
        {
            return scenario.Relation switch
            {
                ControlPlaneLinkRelations.CreatePreview =>
                    ControlPlanePageHalTargets.DeploymentsCollection(scenario.Relation),
                ControlPlaneLinkRelations.Preview or ControlPlaneLinkRelations.LatestRevision
                    or ControlPlaneLinkRelations.LatestOperation =>
                    ControlPlanePageHalTargets.Deployment(deploymentId, scenario.Relation),
                ControlPlaneLinkRelations.Approve or ControlPlaneLinkRelations.Provision =>
                    ControlPlanePageHalTargets.Revision(deploymentId, 7, scenario.Relation),
                ControlPlaneLinkRelations.Cancel or ControlPlaneLinkRelations.Self =>
                    ControlPlanePageHalTargets.Operation(operationId, scenario.Relation),
                _ => null
            };
        }

        if (scenario.Pair.StartsWith("Fleet/", StringComparison.Ordinal))
        {
            return ControlPlanePageHalTargets.Fleet(scenario.Relation);
        }

        if (scenario.Pair.StartsWith("Overview/", StringComparison.Ordinal))
        {
            return scenario.Relation is ControlPlaneLinkRelations.RunningDeployments
                or ControlPlaneLinkRelations.Servers
                    ? ControlPlanePageHalTargets.Connection(connectionId, scenario.Relation)
                    : ControlPlanePageHalTargets.ManagedInstance(instanceId, scenario.Relation);
        }

        if (scenario.Pair.StartsWith("Webhooks/", StringComparison.Ordinal))
        {
            return ControlPlanePageHalTargets.WebhookPublication(publicationId, scenario.Relation);
        }

        return null;
    }

    private static string ExpectedFactory(HalScenario scenario)
    {
        if (scenario.Pair.StartsWith("Connections/", StringComparison.Ordinal))
        {
            return scenario.Relation == ControlPlaneLinkRelations.Create
                ? nameof(ControlPlanePageHalTargets.ConnectionsCollection)
                : nameof(ControlPlanePageHalTargets.Connection);
        }

        if (scenario.Pair.StartsWith("Customers/ControlPlaneCustomersPage", StringComparison.Ordinal))
        {
            return nameof(ControlPlanePageHalTargets.CustomersCollection);
        }

        if (scenario.Pair.StartsWith("Customers/", StringComparison.Ordinal))
        {
            return nameof(ControlPlanePageHalTargets.Customer);
        }

        if (scenario.Pair.StartsWith("Deployments/", StringComparison.Ordinal))
        {
            return scenario.Relation switch
            {
                ControlPlaneLinkRelations.CreatePreview =>
                    nameof(ControlPlanePageHalTargets.DeploymentsCollection),
                ControlPlaneLinkRelations.Preview or ControlPlaneLinkRelations.LatestRevision
                    or ControlPlaneLinkRelations.LatestOperation =>
                    nameof(ControlPlanePageHalTargets.Deployment),
                ControlPlaneLinkRelations.Approve or ControlPlaneLinkRelations.Provision =>
                    nameof(ControlPlanePageHalTargets.Revision),
                ControlPlaneLinkRelations.Cancel or ControlPlaneLinkRelations.Self =>
                    nameof(ControlPlanePageHalTargets.Operation),
                _ => string.Empty
            };
        }

        if (scenario.Pair.StartsWith("Fleet/", StringComparison.Ordinal))
        {
            return nameof(ControlPlanePageHalTargets.Fleet);
        }

        if (scenario.Pair.StartsWith("Webhooks/", StringComparison.Ordinal))
        {
            return nameof(ControlPlanePageHalTargets.WebhookPublication);
        }

        return scenario.Relation is ControlPlaneLinkRelations.RunningDeployments
            or ControlPlaneLinkRelations.Servers
                ? nameof(ControlPlanePageHalTargets.Connection)
                : nameof(ControlPlanePageHalTargets.ManagedInstance);
    }

    internal sealed record HalScenario(
        string Pair,
        string Relation,
        string Method,
        string Href,
        bool Templated = false);

    private sealed record TestHalResource(
        IReadOnlyDictionary<string, ControlPlaneHalLink> Links) : IControlPlaneHalResource;
}
