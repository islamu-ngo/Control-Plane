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
        var signout = layout.Find("form[action='/auth/signout'][method='post']");
        await Assert.That(signout.QuerySelector("button[type='submit']")?.TextContent).IsEqualTo("Sign out");
    }

    [Test]
    public async Task OverviewPage_RendersFocusedManagedInstanceDashboard()
    {
        await using var context = CreateContext();
        var instanceId = Guid.Parse("01980b25-6400-7000-8000-000000000201");
        var customerId = Guid.Parse("01980b25-6400-7000-8000-000000000202");
        var now = new DateTimeOffset(2026, 7, 11, 23, 45, 0, TimeSpan.Zero);
        var summary = new ControlPlaneManagedEventInstanceSummary(
            instanceId,
            customerId,
            "ISLAMU Event Production",
            ControlPlaneEventDeploymentMode.SingleTenant,
            ControlPlaneManagedEventEnvironment.Production,
            ControlPlaneManagedEventInstanceOrigin.Adopted,
            new Uri("https://event.islamu.test/"),
            "1.2.3",
            ControlPlaneInstanceRegistrationState.Registered,
            ControlPlaneInstanceTrustState.Trusted,
            ControlPlaneInstanceCompatibilityState.Compatible,
            now,
            ControlPlaneHal.EmptyLinks);
        var instance = new ControlPlaneManagedEventInstance(
            instanceId,
            customerId,
            null,
            summary.DisplayName,
            summary.EventDeploymentMode,
            summary.Environment,
            summary.Origin,
            summary.PublicEndpoint,
            new Uri("https://event.islamu.test/api/management/"),
            Guid.Parse("01980b25-6400-7000-8000-000000000203"),
            summary.EventVersion,
            "1.0",
            summary.RegistrationState,
            summary.TrustState,
            summary.CompatibilityState,
            [],
            new ControlPlaneManagedEventInstanceHealth(
                ControlPlaneInstanceHealthState.Healthy,
                ControlPlaneInstanceCompatibilityState.Compatible,
                "1.2.3",
                now,
                now),
            [],
            [],
            [],
            [],
            now.AddDays(-1),
            now,
            new Dictionary<string, ControlPlaneHalLink>
            {
                [ControlPlaneLinkRelations.RefreshStatus] = new(
                    $"/api/managed-event-instances/{instanceId}/status:refresh",
                    "POST"),
                [ControlPlaneLinkRelations.Restart] = new(
                    $"/api/managed-event-instances/{instanceId}/restart",
                    "POST"),
                [ControlPlaneLinkRelations.Redeploy] = new(
                    $"/api/managed-event-instances/{instanceId}/redeploy",
                    "POST")
            });
        context.Services.AddSingleton(Fake<IControlPlaneManagedInstanceService>(
            (nameof(IControlPlaneManagedInstanceService.ListAsync), ControlPlaneResult.Success(
                new ControlPlanePage<ControlPlaneManagedEventInstanceSummary>(
                    [summary], 1, 20, 1, 1, ControlPlaneHal.EmptyLinks))),
            (nameof(IControlPlaneManagedInstanceService.GetAsync), ControlPlaneResult.Success(instance))));
        context.Services.AddSingleton(Fake<IControlPlaneInfrastructureService>());

        var page = context.Render(Page("ControlPlaneOverviewPage"));

        await Assert.That(page.Find("h1").TextContent).IsEqualTo("ISLAMU Event Production");
        await Assert.That(page.Markup).Contains("Single tenant");
        await Assert.That(page.Markup).Contains("Healthy");
        await Assert.That(page.Markup).Contains("Refresh status");
        await Assert.That(page.Markup).Contains("Restart");
        await Assert.That(page.Markup).Contains("Redeploy");
    }

    [Test]
    public async Task FleetPage_RendersWithFleetServices()
    {
        await using var context = CreateContext();
        var now = new DateTimeOffset(2026, 7, 10, 20, 0, 0, TimeSpan.Zero);
        var partner = new ControlPlanePartner(
            Guid.Parse("01980b25-6400-7000-8000-000000000301"),
            "ISLAMU Managed Hosting",
            ControlPlaneAccountStatus.Active,
            1,
            new ControlPlaneCapacityPolicy(100, 20, 50, 20, 20, 1),
            now.AddDays(-1),
            now);
        context.Services.AddSingleton(Fake<IControlPlanePartnerService>(
            (nameof(IControlPlanePartnerService.GetContextAsync), ControlPlaneResult.Success(
                new ControlPlanePartnerContext(partner, ControlPlaneHal.EmptyLinks)))));
        context.Services.AddSingleton(Fake<IControlPlaneCustomerService>(
            (nameof(IControlPlaneCustomerService.ListAsync), EmptyPage<ControlPlaneCustomer>())));
        context.Services.AddSingleton(Fake<IControlPlaneInfrastructureService>(
            (nameof(IControlPlaneInfrastructureService.ListAsync), EmptyPage<ControlPlaneCoolifyConnection>())));
        context.Services.AddSingleton(Fake<IControlPlaneDeploymentService>(
            (nameof(IControlPlaneDeploymentService.ListAsync), EmptyPage<ControlPlaneDeployment>())));
        context.Services.AddSingleton(Fake<IControlPlaneFleetOperationsService>(
            (nameof(IControlPlaneFleetOperationsService.GetAsync), ControlPlaneResult.Success(
                new ControlPlaneFleetOperations(
                    [],
                    new ControlPlaneFleetSummary(0, 0, 0, 0, 0, 0, 0, 0, 0),
                    1,
                    50,
                    0,
                    0,
                    false,
                    ControlPlaneHal.EmptyLinks)))));
        context.Render<MudBlazor.MudPopoverProvider>();

        var page = context.Render(Page("ControlPlaneFleetPage"));

        await Assert.That(page.Find("h1").TextContent).IsEqualTo("Fleet");
        await Assert.That(page.Markup).Contains("ISLAMU Managed Hosting");
        await Assert.That(page.Markup).Contains("Fleet operations");
    }

    [Test]
    public async Task CustomersPage_RendersWithCustomerService()
    {
        using var context = CreateContext();
        context.Services.AddSingleton(Fake<IControlPlaneCustomerService>(
            (nameof(IControlPlaneCustomerService.ListAsync), EmptyPage<ControlPlaneCustomer>())));

        var page = context.Render(Page("ControlPlaneCustomersPage"));

        await Assert.That(page.Find("h1").TextContent).IsEqualTo("Customers");
        await Assert.That(page.Markup).Contains("No customers found.");
    }

    [Test]
    public async Task CustomerDetailPage_RendersWithOperationsSummary()
    {
        using var context = CreateContext();
        var customer = Customer("Managed Customer", ControlPlaneHal.EmptyLinks);
        context.Services.AddSingleton(CustomerService(customer));

        var page = context.Render(Page(
            "ControlPlaneCustomerDetailPage",
            ("CustomerId", customer.Id)));

        await Assert.That(page.Find("h1").TextContent).IsEqualTo("Managed Customer");
        await Assert.That(page.Markup).Contains("No managed instances.");
        await Assert.That(page.Markup).Contains("Recent operations");
    }

    [Test]
    public async Task ConnectionsPage_RendersWithInfrastructureService()
    {
        using var context = CreateContext();
        context.Services.AddSingleton(Fake<IControlPlaneInfrastructureService>(
            (nameof(IControlPlaneInfrastructureService.ListAsync), EmptyPage<ControlPlaneCoolifyConnection>())));

        var page = context.Render(Page("ControlPlaneConnectionsPage"));

        await Assert.That(page.Find("h1").TextContent).IsEqualTo("Connections");
        await Assert.That(page.Markup).Contains("No connections returned.");
    }

    [Test]
    public async Task DeploymentsPage_RendersWithDeploymentServices()
    {
        await using var context = CreateContext();
        context.Services.AddSingleton(Fake<IControlPlaneDeploymentService>(
            (nameof(IControlPlaneDeploymentService.ListAsync), EmptyPage<ControlPlaneDeployment>())));
        context.Services.AddSingleton(Fake<IControlPlaneCustomerService>(
            (nameof(IControlPlaneCustomerService.ListAsync), EmptyPage<ControlPlaneCustomer>())));
        context.Services.AddSingleton(Fake<IControlPlaneInfrastructureService>(
            (nameof(IControlPlaneInfrastructureService.ListAsync), EmptyPage<ControlPlaneCoolifyConnection>())));
        context.Render<MudBlazor.MudPopoverProvider>();

        var page = context.Render(Page("ControlPlaneDeploymentsPage"));

        await Assert.That(page.Find("h1").TextContent).IsEqualTo("Deployments");
        await Assert.That(page.Markup).Contains("No deployments.");
    }

    [Test]
    public async Task CustomerLifecycleActions_RenderOnlyForAdvertisedHalLinks()
    {
        using var advertisedContext = CreateContext();
        var archiveLink = new Dictionary<string, ControlPlaneHalLink>
        {
            [ControlPlaneLinkRelations.Archive] = new("/api/customers/managed/archive", "POST")
        };
        var advertisedCustomer = Customer("Managed Customer", archiveLink);
        advertisedContext.Services.AddSingleton(CustomerService(advertisedCustomer));
        var advertised = advertisedContext.Render(Page(
            "ControlPlaneCustomerDetailPage",
            ("CustomerId", advertisedCustomer.Id)));

        using var hiddenContext = CreateContext();
        var hiddenCustomer = Customer("Restricted Customer", ControlPlaneHal.EmptyLinks);
        hiddenContext.Services.AddSingleton(CustomerService(hiddenCustomer));
        var hidden = hiddenContext.Render(Page(
            "ControlPlaneCustomerDetailPage",
            ("CustomerId", hiddenCustomer.Id)));

        await Assert.That(advertised.FindAll("button").Count(button =>
            button.TextContent.Trim() == "Archive")).IsEqualTo(1);
        await Assert.That(hidden.FindAll("button").Count(button =>
            button.TextContent.Trim() == "Archive")).IsEqualTo(0);
    }

    private static object EmptyPage<T>() =>
        ControlPlaneResult.Success(new ControlPlanePage<T>(
            [], 1, 50, 0, 0, ControlPlaneHal.EmptyLinks));

    private static ControlPlaneCustomer Customer(
        string displayName,
        IReadOnlyDictionary<string, ControlPlaneHalLink> links)
    {
        var now = new DateTimeOffset(2026, 7, 12, 12, 0, 0, TimeSpan.Zero);
        return new(
            Guid.CreateVersion7(),
            Guid.Parse("01980b25-6400-7000-8000-000000000302"),
            displayName,
            "customer-001",
            "partner-reference",
            ControlPlaneAccountStatus.Active,
            1,
            now.AddDays(-1),
            now,
            links);
    }

    private static IControlPlaneCustomerService CustomerService(ControlPlaneCustomer customer) =>
        Fake<IControlPlaneCustomerService>(
            (nameof(IControlPlaneCustomerService.GetAsync), ControlPlaneResult.Success(customer)),
            (nameof(IControlPlaneCustomerService.GetOperationsSummaryAsync), ControlPlaneResult.Success(
                new ControlPlaneCustomerOperationsSummary(
                    customer,
                    0,
                    0,
                    0,
                    0,
                    0,
                    [],
                    [],
                    [],
                    [],
                    [],
                    ControlPlaneHal.EmptyLinks))));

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
