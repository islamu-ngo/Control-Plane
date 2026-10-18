// ABOUTME: Characterizes the imported Client RCL through its executable routes, HAL helpers, and result models.
// ABOUTME: Keeps temporary instance and tenant console debt explicit until Phase 2 relocates or renames it.

using System.Reflection;
using Event.ControlPlane.Client;
using Event.ControlPlane.Client.Contracts;
using Event.ControlPlane.Client.Routing;
using Microsoft.AspNetCore.Components;

namespace Event.ControlPlane.Migration.CharacterizationTests;

public sealed class ControlPlaneClientContractCharacterizationTests
{
    private static readonly string[] ExpectedRouteDescriptors =
    [
        "overview|/admin/instance",
        "fleet|/admin/instance/fleet",
        "customers|/admin/instance/customers",
        "customer-detail|/admin/instance/customers/{CustomerId}",
        "connections|/admin/instance/connections",
        "deployments|/admin/instance/deployments",
        "webhooks|/admin/instance/webhooks"
    ];

    [Test]
    public async Task RouteCatalog_ExposesTheCompleteImportedCatalogAndStableKeys()
    {
        var catalog = new ControlPlaneRouteCatalog();
        var actualDescriptors = catalog.All.Select(route => $"{route.Key}|{route.Path}").ToArray();
        var declaredKeys = typeof(ControlPlaneRouteKeys)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToArray();

        await Assert.That(catalog.Root).IsEqualTo("/admin/instance");
        await Assert.That(actualDescriptors).IsEquivalentTo(ExpectedRouteDescriptors);
        await Assert.That(declaredKeys).IsEquivalentTo(ExpectedRouteDescriptors.Select(route => route.Split('|')[0]));
        await Assert.That(catalog.Navigation.Select(route => route.Key)).IsEquivalentTo(
            ["overview", "fleet", "customers", "connections", "deployments", "webhooks"]);
        await Assert.That(catalog.TenantNavigation).IsEmpty();
    }

    [Test]
    public async Task ClientAssembly_DiscoversEveryImportedRoutableRclComponent()
    {
        var assembly = ControlPlaneClientAssembly.Value;
        var routes = assembly.GetTypes()
            .SelectMany(type => type.GetCustomAttributes<RouteAttribute>().Select(route => $"{type.Name}|{route.Template}"))
            .ToArray();

        await Assert.That(assembly).IsSameReferenceAs(typeof(ControlPlaneRouteCatalog).Assembly);
        await Assert.That(assembly.GetName().Name).IsEqualTo("Event.ControlPlane.Client");
        await Assert.That(routes).IsEquivalentTo(
        [
            "ControlPlaneOverviewPage|/admin/instance",
            "ControlPlaneFleetPage|/admin/instance/fleet",
            "ControlPlaneCustomersPage|/admin/instance/customers",
            "ControlPlaneCustomerDetailPage|/admin/instance/customers/{CustomerId:guid}",
            "ControlPlaneConnectionsPage|/admin/instance/connections",
            "ControlPlaneDeploymentsPage|/admin/instance/deployments",
            "ControlPlaneWebhookPublicationsPage|/admin/instance/webhooks"
        ]);
    }

    [Test]
    public async Task HalLookup_RequiresExactRelationMethodRelativeTargetAndTemplateShape()
    {
        var customerId = Guid.Parse("01980b25-6400-7000-8000-000000000111");
        string expectedHref = $"/api/customers/{customerId}/archive";
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            [ControlPlaneLinkRelations.Archive] = new(expectedHref, "POST")
        };
        var customer = new ControlPlaneCustomer(
            customerId,
            Guid.CreateVersion7(),
            "North",
            null,
            null,
            ControlPlaneAccountStatus.Active,
            7,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            links);

        await Assert.That(ControlPlaneHal.HasLink(
            customer,
            ControlPlaneLinkRelations.Archive,
            "POST",
            expectedHref)).IsTrue();
        await Assert.That(ControlPlaneHal.HasLink(
            customer,
            ControlPlaneLinkRelations.Archive,
            "PUT",
            expectedHref)).IsFalse();
        await Assert.That(ControlPlaneHal.HasLink(
            customer,
            ControlPlaneLinkRelations.Archive,
            "POST",
            $"/api/customers/{Guid.CreateVersion7()}/archive")).IsFalse();
        await Assert.That(ControlPlaneHal.HasLink(
            (IControlPlaneHalResource?)null,
            ControlPlaneLinkRelations.Archive,
            "POST",
            expectedHref)).IsFalse();
        await Assert.That(ControlPlaneHal.HasLink(
            (IReadOnlyDictionary<string, ControlPlaneHalLink>?)null,
            ControlPlaneLinkRelations.Archive,
            "POST",
            expectedHref)).IsFalse();
    }

    [Arguments("https://control-plane.test/api/customers/1/archive")]
    [Arguments("//control-plane.test/api/customers/1/archive")]
    [Arguments("/api/customers/1/../2/archive")]
    [Arguments("/api/customers/1/%2e%2e/2/archive")]
    [Arguments("/api/customers/2/archive")]
    [Arguments("/api/customers/1/archive#fragment")]
    [Test]
    public async Task HalLookup_HostileOrCrossResourceTargetNeverEnables(string href)
    {
        const string expected = "/api/customers/1/archive";
        var links = new Dictionary<string, ControlPlaneHalLink>
        {
            [ControlPlaneLinkRelations.Archive] = new(href, "POST")
        };

        await Assert.That(ControlPlaneHal.HasLink(
            links,
            ControlPlaneLinkRelations.Archive,
            "POST",
            expected)).IsFalse();
    }

    [Test]
    public async Task HalLookup_RejectsWrongCaseDuplicateAndTemplateMismatch()
    {
        const string template = "/api/infrastructure-connections/coolify/1/projects/{projectUuid}/environments";
        var duplicate = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            [ControlPlaneLinkRelations.ProjectEnvironments] = new(template, "GET", Templated: true),
            ["PROJECT-ENVIRONMENTS"] = new(template, "GET", Templated: true)
        };
        var wrongCase = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["PROJECT-ENVIRONMENTS"] = new(template, "GET", Templated: true)
        };
        var notTemplated = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            [ControlPlaneLinkRelations.ProjectEnvironments] = new(template, "GET", Templated: false)
        };

        await Assert.That(ControlPlaneHal.HasLink(
            duplicate,
            ControlPlaneLinkRelations.ProjectEnvironments,
            "GET",
            template,
            templated: true)).IsFalse();
        await Assert.That(ControlPlaneHal.HasLink(
            wrongCase,
            ControlPlaneLinkRelations.ProjectEnvironments,
            "GET",
            template,
            templated: true)).IsFalse();
        await Assert.That(ControlPlaneHal.HasLink(
            notTemplated,
            ControlPlaneLinkRelations.ProjectEnvironments,
            "GET",
            template,
            templated: true)).IsFalse();
    }

    [Test]
    public async Task HalLookup_DeploymentRevisionRequiresTheExactResourceAndRevisionTarget()
    {
        var deploymentId = Guid.Parse("01980b25-6400-7000-8000-000000000431");
        string revisionSeven = $"/api/event-deployments/{deploymentId}/revisions/7/approve";
        var links = new Dictionary<string, ControlPlaneHalLink>
        {
            [ControlPlaneLinkRelations.Approve] = new(revisionSeven, "POST")
        };

        await Assert.That(ControlPlaneHal.HasLink(
            links,
            ControlPlaneLinkRelations.Approve,
            "POST",
            revisionSeven)).IsTrue();
        await Assert.That(ControlPlaneHal.HasLink(
            links,
            ControlPlaneLinkRelations.Approve,
            "POST",
            $"/api/event-deployments/{deploymentId}/revisions/8/approve")).IsFalse();
        await Assert.That(ControlPlaneHal.HasLink(
            links,
            ControlPlaneLinkRelations.Approve,
            "POST",
            $"/api/event-deployments/{Guid.CreateVersion7()}/revisions/7/approve")).IsFalse();
    }

    [Test]
    public async Task CommandResultProblemAndSeverityModels_PreserveImportedSemantics()
    {
        var retry = new Dictionary<string, ControlPlaneHalLink>
        {
            [ControlPlaneLinkRelations.Retry] = new("/retry", "POST")
        };
        var succeeded = ControlPlaneCommandResult.Succeeded("Applied", retry);
        var failed = ControlPlaneCommandResult.Failed("Rejected", "invalid", 422, ["Name is required"]);
        var value = new object();
        var success = ControlPlaneResult.Success(value);
        var failure = ControlPlaneResult.Failure<object>(
            ControlPlaneResultKind.RateLimited,
            new ControlPlaneProblem("rate_limited", "Try later", 429));
        string[] severities =
        [
            ControlPlaneSeverity.Neutral,
            ControlPlaneSeverity.Info,
            ControlPlaneSeverity.Success,
            ControlPlaneSeverity.Warning,
            ControlPlaneSeverity.Error
        ];

        await Assert.That(succeeded.Success).IsTrue();
        await Assert.That(succeeded.Errors).IsEmpty();
        await Assert.That(succeeded.Links).ContainsKey(ControlPlaneLinkRelations.Retry);
        await Assert.That(failed.Success).IsFalse();
        await Assert.That(failed.FailureCode).IsEqualTo("invalid");
        await Assert.That(failed.StatusCode).IsEqualTo(422);
        await Assert.That(failed.Errors).IsEquivalentTo(["Name is required"]);
        await Assert.That(failed.Links).IsEmpty();
        await Assert.That(success.IsSuccess).IsTrue();
        await Assert.That(success.Value).IsSameReferenceAs(value);
        await Assert.That(failure.IsSuccess).IsFalse();
        await Assert.That(failure.Kind).IsEqualTo(ControlPlaneResultKind.RateLimited);
        await Assert.That(failure.Problem!.Errors).IsEmpty();
        await Assert.That(severities).IsEquivalentTo(["neutral", "info", "success", "warning", "error"]);
    }

    [Test]
    public async Task CompletedMigration_RemovesObsoleteRoutesAndLabels()
    {
        var layout = ReadImportedSource("src/Event.ControlPlane.Blazor/Components/Layout/ControlPlaneLayout.razor");
        var instanceRoot = ReadRouteConstant(nameof(ControlPlaneRoutes.Root));

        await Assert.That(instanceRoot).IsEqualTo("/admin/instance");
        await Assert.That(layout).Contains("Event Control Plane");
        await Assert.That(layout).Contains("Managed Event operations");
        await Assert.That(layout).DoesNotContain("Instance console");
        await Assert.That(layout).DoesNotContain("Tenant console");
        await Assert.That(layout).DoesNotContain("Instance administration");
    }

    private static string ReadRouteConstant(string name) =>
        (string)typeof(ControlPlaneRoutes).GetField(name, BindingFlags.Public | BindingFlags.Static)!.GetRawConstantValue()!;

    private static string ReadImportedSource(string relativePath)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Event.ControlPlane.slnx")))
        {
            directory = directory.Parent;
        }

        return directory is null
            ? throw new DirectoryNotFoundException("Could not locate the Control Plane repository root.")
            : File.ReadAllText(Path.Combine(directory.FullName, relativePath));
    }
}
