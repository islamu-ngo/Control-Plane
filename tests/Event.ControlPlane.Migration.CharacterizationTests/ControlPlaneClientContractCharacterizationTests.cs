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
        "deployments|/admin/instance/deployments"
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
            ["overview", "fleet", "customers", "connections", "deployments"]);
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
            "ControlPlaneDeploymentsPage|/admin/instance/deployments"
        ]);
    }

    [Test]
    public async Task HalLookup_IsNullSafeAndUsesServerProvidedRelations()
    {
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.OrdinalIgnoreCase)
        {
            ["SUSPEND"] = new("/api/tenants/1/suspend", "POST")
        };
        var tenant = new ControlPlaneTenantSummary(Guid.NewGuid(), "North", "north", "active", Links: links);

        await Assert.That(ControlPlaneHal.HasLink(tenant, ControlPlaneLinkRelations.Suspend)).IsTrue();
        await Assert.That(ControlPlaneHal.HasLink(tenant, ControlPlaneLinkRelations.Archive)).IsFalse();
        await Assert.That(ControlPlaneHal.HasLink((IControlPlaneHalResource?)null, ControlPlaneLinkRelations.Suspend)).IsFalse();
        await Assert.That(ControlPlaneHal.HasLink((IReadOnlyDictionary<string, ControlPlaneHalLink>?)null, ControlPlaneLinkRelations.Suspend)).IsFalse();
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
