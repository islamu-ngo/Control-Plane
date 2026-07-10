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
        "tenants|/admin/instance/tenants",
        "tenant-configuration|/admin/instance/tenants/{TenantId}/configuration",
        "domains|/admin/instance/domains",
        "operations|/admin/instance/operations",
        "plans|/admin/instance/plans",
        "plan-detail|/admin/instance/plans/{Key}",
        "onboarding|/admin/instance/onboarding",
        "health|/admin/instance/health",
        "storage|/admin/instance/storage",
        "jobs|/admin/instance/jobs",
        "security|/admin/instance/security",
        "policies|/admin/instance/policies",
        "tenant-overview|/tenant/{TenantSlug}",
        "tenant-settings|/tenant/{TenantSlug}/settings",
        "tenant-branding|/tenant/{TenantSlug}/branding",
        "tenant-moderation|/tenant/{TenantSlug}/moderation",
        "tenant-users|/tenant/{TenantSlug}/users",
        "tenant-footer-navigation|/tenant/{TenantSlug}/footer-navigation",
        "tenant-reports|/tenant/{TenantSlug}/reports",
        "tenant-events|/tenant/{TenantSlug}/events",
        "tenant-policies|/tenant/{TenantSlug}/policies"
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
            ["overview", "tenants", "domains", "operations", "plans", "onboarding", "health", "storage", "jobs", "security", "policies"]);
        await Assert.That(catalog.TenantNavigation.Select(route => route.Key)).IsEquivalentTo(
            ["tenant-overview", "tenant-settings", "tenant-branding", "tenant-moderation", "tenant-users", "tenant-footer-navigation", "tenant-reports", "tenant-events", "tenant-policies"]);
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
            "ControlPlaneOperationsPage|/admin/instance/operations",
            "ControlPlanePlansPage|/admin/instance/plans",
            "ControlPlanePlanDetailPage|/admin/instance/plans/{Key}",
            "ControlPlaneTenantConfigurationPage|/admin/instance/tenants/{TenantId:guid}/configuration",
            "ControlPlaneTenantsPage|/admin/instance/tenants",
            "ControlPlaneDomainsPage|/admin/instance/domains"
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
    public async Task TemporaryObsoleteRoutesAndLabels_RemainExplicitMigrationDebt()
    {
        var layout = ReadImportedSource("src/Event.ControlPlane.Blazor/Components/Layout/ControlPlaneLayout.razor");
        var instanceRoot = ReadRouteConstant(nameof(ControlPlaneRoutes.Root));
        var tenantRoot = ReadRouteConstant(nameof(ControlPlaneRoutes.TenantRoot));

        await Assert.That(instanceRoot).IsEqualTo("/admin/instance");
        await Assert.That(tenantRoot).IsEqualTo("/tenant/{TenantSlug}");
        await Assert.That(layout).Contains("Instance console");
        await Assert.That(layout).Contains("Tenant console");
        await Assert.That(layout).Contains("Instance administration");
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
