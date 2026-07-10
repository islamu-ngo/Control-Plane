// ABOUTME: Renders one representative page from each imported Control Plane Client feature area with bUnit.
// ABOUTME: Uses focused service proxies and MudBlazor registrations so tests execute the real Razor components.

using System.Reflection;
using Bunit;
using Event.ControlPlane.Client;
using Event.ControlPlane.Client.Contracts;
using Event.ControlPlane.Client.Routing;
using Event.ControlPlane.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Services;

namespace Event.ControlPlane.Migration.CharacterizationTests;

public sealed class ControlPlanePageRenderingCharacterizationTests
{
    [Test]
    public async Task ControlPlaneLayout_RendersActualImportedOperatorShell()
    {
        await using var context = CreateContext();
        var routeCatalog = new ControlPlaneRouteCatalog();
        context.Services.AddSingleton<IControlPlaneRouteCatalog>(routeCatalog);
        RenderFragment body = builder => builder.AddContent(0, "Rendered layout body");

        var layoutType = typeof(ControlPlanePageRenderingCharacterizationTests).Assembly
            .GetTypes()
            .Single(type => type.Name == "ControlPlaneLayout");
        var layout = context.Render(Component(layoutType, ("Body", body)));

        await Assert.That(layout.Find("a.cp-skip-link").GetAttribute("href")).IsEqualTo("#main-content");
        await Assert.That(layout.Find("a.cp-skip-link").TextContent).IsEqualTo("Skip to content");
        await Assert.That(layout.Find("aside.cp-sidebar").GetAttribute("aria-label")).IsEqualTo("Control-plane navigation");
        await Assert.That(layout.FindAll("nav.cp-nav a.cp-nav__link").Count).IsEqualTo(routeCatalog.Navigation.Count);
        await Assert.That(layout.Find("main#main-content").GetAttribute("tabindex")).IsEqualTo("-1");
        await Assert.That(layout.Find("main#main-content").TextContent).Contains("Rendered layout body");
        await Assert.That(layout.Find("a.cp-link[href='/auth/signout']").TextContent).IsEqualTo("Sign out");
    }

    [Test]
    public async Task OverviewPage_RendersWithOverviewService()
    {
        using var context = CreateContext();
        context.Services.AddSingleton(Fake<IControlPlaneOverviewService>(
            (nameof(IControlPlaneOverviewService.GetOverviewAsync), ControlPlaneResult.Success(
                new ControlPlaneOverview(
                    "multi-tenant",
                    "1.2.3",
                    "event.test",
                    "admin.event.test",
                    [new ControlPlaneStatusCard("api", "API", "Ready", ControlPlaneSeverity.Success)],
                    [])))));

        var page = context.Render(Page("ControlPlaneOverviewPage"));

        await Assert.That(page.Markup).Contains("Event Control Plane");
        await Assert.That(page.Markup).Contains("multi-tenant");
        await Assert.That(page.Markup).Contains("Ready");
    }

    [Test]
    public async Task OperationsPage_RendersWithOperationsService()
    {
        using var context = CreateContext();
        var generatedAt = new DateTimeOffset(2026, 7, 10, 20, 0, 0, TimeSpan.Zero);
        context.Services.AddSingleton(Fake<IControlPlaneOperationsService>(
            (nameof(IControlPlaneOperationsService.GetOperationsAsync), ControlPlaneResult.Success(
                new ControlPlaneOperations(generatedAt, [], []))),
            (nameof(IControlPlaneOperationsService.GetDeploymentModeRunbookAsync), ControlPlaneResult.Success(
                new ControlPlaneDeploymentModeRunbook("multi-tenant", 2, generatedAt, [], [])))));

        var page = context.Render(Page("ControlPlaneOperationsPage"));

        await Assert.That(page.Markup).Contains("Deployment mode runbook");
        await Assert.That(page.Markup).Contains("multi-tenant");
        await Assert.That(page.Markup).Contains("No operations reported");
    }

    [Test]
    public async Task PlansPage_RendersWithPlanService()
    {
        using var context = CreateContext();
        context.Services.AddSingleton(Fake<IControlPlanePlanService>(
            (nameof(IControlPlanePlanService.GetPlansAsync), ControlPlaneResult.Success(ControlPlaneTenantPlanList.Empty()))));

        var page = context.Render(Page("ControlPlanePlansPage"));

        await Assert.That(page.Find("h1").TextContent).IsEqualTo("Plans");
        await Assert.That(page.Markup).Contains("No plans yet");
    }

    [Test]
    public async Task TenantConfigurationPage_RendersWithConfigurationService()
    {
        using var context = CreateContext();
        var tenantId = Guid.Parse("018f5d84-2ae7-7a45-93ae-6b2ce55bd110");
        context.Services.AddSingleton(Fake<IControlPlaneTenantConfigurationService>(
            (nameof(IControlPlaneTenantConfigurationService.GetEffectiveConfigurationAsync), ControlPlaneResult.Success(
                new ControlPlaneTenantEffectiveConfiguration(tenantId, null, [], [])))));
        context.Services.AddSingleton(Fake<IControlPlanePlanService>());

        var page = context.Render(Page("ControlPlaneTenantConfigurationPage", ("TenantId", tenantId)));

        await Assert.That(page.Markup).Contains("Tenant configuration");
        await Assert.That(page.Markup).Contains(tenantId.ToString());
        await Assert.That(page.Markup).Contains("No settings");
    }

    [Test]
    public async Task TenantsPage_RendersWithTenantService()
    {
        using var context = CreateContext();
        context.Services.AddSingleton(Fake<IControlPlaneTenantService>(
            (nameof(IControlPlaneTenantService.GetTenantsAsync), ControlPlaneResult.Success(ControlPlaneTenantList.Empty()))));

        var page = context.Render(Page("ControlPlaneTenantsPage"));

        await Assert.That(page.Find("h1").TextContent).IsEqualTo("Tenants");
        await Assert.That(page.Markup).Contains("No tenants yet");
    }

    [Test]
    public async Task DomainsPage_RendersWithDomainService()
    {
        using var context = CreateContext();
        context.Services.AddSingleton(Fake<IControlPlaneDomainService>(
            (nameof(IControlPlaneDomainService.GetDomainsAsync), ControlPlaneResult.Success(ControlPlaneDomainList.Empty()))));

        var page = context.Render(Page("ControlPlaneDomainsPage"));

        await Assert.That(page.Find("h1").TextContent).IsEqualTo("Domains");
        await Assert.That(page.Markup).Contains("No domains reported");
    }

    [Test]
    public async Task TenantLifecycleActions_RenderOnlyForAdvertisedHalLinks()
    {
        using var context = CreateContext();
        var suspendLink = new Dictionary<string, ControlPlaneHalLink>
        {
            [ControlPlaneLinkRelations.Suspend] = new("/api/tenants/north/suspend", "POST")
        };
        var tenants = new ControlPlaneTenantList(
        [
            new ControlPlaneTenantSummary(Guid.NewGuid(), "North", "north", "active", Links: suspendLink),
            new ControlPlaneTenantSummary(Guid.NewGuid(), "South", "south", "active")
        ], 2);
        context.Services.AddSingleton(Fake<IControlPlaneTenantService>(
            (nameof(IControlPlaneTenantService.GetTenantsAsync), ControlPlaneResult.Success(tenants))));

        var page = context.Render(Page("ControlPlaneTenantsPage"));

        await Assert.That(page.FindAll("button[aria-label='Suspend North']").Count).IsEqualTo(1);
        await Assert.That(page.FindAll("button[aria-label='Suspend South']").Count).IsEqualTo(0);
    }

    private static BunitContext CreateContext()
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddMudServices();
        return context;
    }

    private static RenderFragment Page(string componentName, params (string Name, object Value)[] parameters) =>
        Component(
            ControlPlaneClientAssembly.Value.GetTypes().Single(type => type.Name == componentName),
            parameters);

    private static RenderFragment Component(Type componentType, params (string Name, object Value)[] parameters)
    {
        return builder =>
        {
            builder.OpenComponent(0, componentType);
            for (var index = 0; index < parameters.Length; index++)
            {
                builder.AddAttribute(1, parameters[index].Name, parameters[index].Value);
            }

            builder.CloseComponent();
        };
    }

    private static T Fake<T>(params (string Method, object Result)[] results) where T : class
    {
        var service = DispatchProxy.Create<T, FocusedServiceProxy<T>>();
        ((FocusedServiceProxy<T>)(object)service).Results = results.ToDictionary(item => item.Method, item => item.Result);
        return service;
    }

    private class FocusedServiceProxy<T> : DispatchProxy where T : class
    {
        private static readonly MethodInfo FromResult = typeof(Task)
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(method => method.Name == nameof(Task.FromResult) && method.IsGenericMethod);

        public IReadOnlyDictionary<string, object> Results { get; set; } = new Dictionary<string, object>();

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(targetMethod);
            if (!Results.TryGetValue(targetMethod.Name, out var result))
            {
                throw new InvalidOperationException($"The focused fake did not configure {typeof(T).Name}.{targetMethod.Name}.");
            }

            var resultType = targetMethod.ReturnType.GetGenericArguments().Single();
            return FromResult.MakeGenericMethod(resultType).Invoke(null, [result]);
        }
    }
}
