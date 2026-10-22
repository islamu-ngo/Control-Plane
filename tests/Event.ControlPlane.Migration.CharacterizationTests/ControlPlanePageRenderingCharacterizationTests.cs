// ABOUTME: Renders one representative page from each imported Control Plane Client feature area with bUnit.
// ABOUTME: Uses focused service proxies and MudBlazor registrations so tests execute the real Razor components.

using System.Reflection;
using Bunit;
using Event.ControlPlane.Client;
using Event.ControlPlane.Client.Contracts;
using Event.ControlPlane.Client.Routing;
using Event.ControlPlane.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Services;

namespace Event.ControlPlane.Migration.CharacterizationTests;

public sealed partial class ControlPlanePageRenderingCharacterizationTests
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
        var metrics = page.FindAll(".control-plane-fleet__summary > div");
        await Assert.That(metrics.Count).IsEqualTo(7);
        var metricElements = page.FindAll(
            ".control-plane-fleet__summary > div, .control-plane-fleet__summary > div > span, .control-plane-fleet__summary > div > strong");
        await Assert.That(metricElements.Count).IsEqualTo(21);
        await Assert.That(metricElements.All(element => element.Attributes.Any(attribute =>
            attribute.Name.StartsWith("b-", StringComparison.Ordinal)))).IsTrue();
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
        var customerId = Guid.Parse("01980b25-6400-7000-8000-000000000411");
        var archiveLink = new Dictionary<string, ControlPlaneHalLink>
        {
            [ControlPlaneLinkRelations.Archive] = new($"/api/customers/{customerId}/archive", "POST")
        };
        var advertisedCustomer = Customer("Managed Customer", archiveLink, customerId);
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

    [Arguments("https://control-plane.test/api/customers/01980b25-6400-7000-8000-000000000412/archive", "POST")]
    [Arguments("/api/customers/01980b25-6400-7000-8000-000000000413/archive", "POST")]
    [Arguments("/api/customers/01980b25-6400-7000-8000-000000000412/archive", "PUT")]
    [Arguments("/api/customers/01980b25-6400-7000-8000-000000000412/%2e%2e/archive", "POST")]
    [Test]
    public async Task CustomerLifecycleActions_HostileStaleOrWrongMethodLinkNeverRenders(
        string href,
        string method)
    {
        using var context = CreateContext();
        var customerId = Guid.Parse("01980b25-6400-7000-8000-000000000412");
        var customer = Customer(
            "Managed Customer",
            new Dictionary<string, ControlPlaneHalLink>
            {
                [ControlPlaneLinkRelations.Archive] = new(href, method)
            },
            customerId);
        context.Services.AddSingleton(CustomerService(customer));

        var page = context.Render(Page(
            "ControlPlaneCustomerDetailPage",
            ("CustomerId", customer.Id)));

        await Assert.That(page.FindAll("button").Count(button =>
            button.TextContent.Trim() == "Archive")).IsEqualTo(0);
    }

    [Test]
    public async Task CustomerDetail_WrongReturnedCustomerNeverDispatchesRouteCustomerMutation()
    {
        using var context = CreateContext();
        var routeCustomerId = Guid.Parse("01980b25-6400-7000-8000-000000000414");
        var returnedCustomerId = Guid.Parse("01980b25-6400-7000-8000-000000000415");
        var returnedCustomer = Customer(
            "Wrong customer",
            new Dictionary<string, ControlPlaneHalLink>
            {
                [ControlPlaneLinkRelations.Update] = new(
                    $"/api/customers/{returnedCustomerId}",
                    "PUT")
            },
            returnedCustomerId);
        var service = Fake<IControlPlaneCustomerService>(
            (nameof(IControlPlaneCustomerService.GetAsync), ControlPlaneResult.Success(returnedCustomer)),
            (nameof(IControlPlaneCustomerService.GetOperationsSummaryAsync), ControlPlaneResult.Success(
                CustomerSummary(returnedCustomer))),
            (nameof(IControlPlaneCustomerService.UpdateAsync), ControlPlaneResult.Success(returnedCustomer)));
        context.Services.AddSingleton(service);
        var proxy = (FocusedServiceProxy<IControlPlaneCustomerService>)(object)service;

        var page = context.Render(Page(
            "ControlPlaneCustomerDetailPage",
            ("CustomerId", routeCustomerId)));
        var edit = page.FindAll("button").SingleOrDefault(button =>
            button.TextContent.Trim() == "Edit");
        if (edit is not null)
        {
            edit.Click();
            page.FindAll("button").Single(button => button.TextContent.Trim() == "Save").Click();
        }

        await Assert.That(proxy.Calls.GetValueOrDefault(nameof(IControlPlaneCustomerService.UpdateAsync)))
            .IsEqualTo(0);
        await Assert.That(page.Markup).DoesNotContain("Wrong customer");
    }

    [Test]
    public async Task CustomerDetail_WrongSummaryCustomerNeverRendersSummary()
    {
        using var context = CreateContext();
        var routeCustomer = Customer(
            "Route customer",
            ControlPlaneHal.EmptyLinks,
            Guid.Parse("01980b25-6400-7000-8000-000000000418"));
        var wrongSummaryCustomer = Customer(
            "Wrong summary customer",
            ControlPlaneHal.EmptyLinks,
            Guid.Parse("01980b25-6400-7000-8000-000000000419"));
        context.Services.AddSingleton(Fake<IControlPlaneCustomerService>(
            (nameof(IControlPlaneCustomerService.GetAsync), ControlPlaneResult.Success(routeCustomer)),
            (nameof(IControlPlaneCustomerService.GetOperationsSummaryAsync), ControlPlaneResult.Success(
                CustomerSummary(wrongSummaryCustomer)))));

        var page = context.Render(Page(
            "ControlPlaneCustomerDetailPage",
            ("CustomerId", routeCustomer.Id)));

        await Assert.That(page.Find("h1").TextContent).IsEqualTo("Route customer");
        await Assert.That(page.Markup).DoesNotContain("Customer operation totals");
        await Assert.That(page.Markup).DoesNotContain("Recent operations");
    }

    [Test]
    public async Task CustomerDetail_ValidUpdateDispatchesReturnedValidatedIdAndRevision()
    {
        using var context = CreateContext();
        var customerId = Guid.Parse("01980b25-6400-7000-8000-000000000420");
        var customer = Customer(
            "Validated customer",
            new Dictionary<string, ControlPlaneHalLink>
            {
                [ControlPlaneLinkRelations.Update] = new($"/api/customers/{customerId}", "PUT")
            },
            customerId);
        var service = Fake<IControlPlaneCustomerService>(
            (nameof(IControlPlaneCustomerService.GetAsync), ControlPlaneResult.Success(customer)),
            (nameof(IControlPlaneCustomerService.GetOperationsSummaryAsync), ControlPlaneResult.Success(
                CustomerSummary(customer))),
            (nameof(IControlPlaneCustomerService.UpdateAsync), ControlPlaneResult.Success(customer)));
        context.Services.AddSingleton(service);
        var proxy = (FocusedServiceProxy<IControlPlaneCustomerService>)(object)service;
        var page = context.Render(Page(
            "ControlPlaneCustomerDetailPage",
            ("CustomerId", customerId)));

        page.FindAll("button").Single(button => button.TextContent.Trim() == "Edit").Click();
        page.FindAll("button").Single(button => button.TextContent.Trim() == "Save").Click();

        await Assert.That(proxy.LastArguments[nameof(IControlPlaneCustomerService.UpdateAsync)][0])
            .IsEqualTo(customer.Id);
        var request = (ControlPlaneCustomerUpdateRequest)proxy
            .LastArguments[nameof(IControlPlaneCustomerService.UpdateAsync)][1]!;
        await Assert.That(request.ExpectedRevision).IsEqualTo(customer.Revision);
    }

    [Test]
    public async Task Deployments_WrongReturnedDeploymentNeverDispatchesSelectedDeploymentRevision()
    {
        await using var context = CreateContext();
        var selectedDeployment = Deployment(
            Guid.Parse("01980b25-6400-7000-8000-000000000416"),
            "Selected deployment",
            ControlPlaneHal.EmptyLinks);
        var returnedDeployment = Deployment(
            Guid.Parse("01980b25-6400-7000-8000-000000000417"),
            "Wrong deployment",
            new Dictionary<string, ControlPlaneHalLink>
            {
                [ControlPlaneLinkRelations.LatestRevision] = new(
                    "/api/event-deployments/01980b25-6400-7000-8000-000000000417/revisions/latest",
                    "GET")
            });
        var service = Fake<IControlPlaneDeploymentService>(
            (nameof(IControlPlaneDeploymentService.ListAsync), ControlPlaneResult.Success(
                new ControlPlanePage<ControlPlaneDeployment>(
                    [selectedDeployment], 1, 50, 1, 1, ControlPlaneHal.EmptyLinks))),
            (nameof(IControlPlaneDeploymentService.GetAsync), ControlPlaneResult.Success(returnedDeployment)),
            (nameof(IControlPlaneDeploymentService.GetLatestRevisionAsync),
                ControlPlaneResult.Failure<ControlPlaneDeploymentRevision>(
                    ControlPlaneResultKind.NotFound,
                    new ControlPlaneProblem("not_found", "No revision."))));
        context.Services.AddSingleton(service);
        context.Services.AddSingleton(Fake<IControlPlaneCustomerService>(
            (nameof(IControlPlaneCustomerService.ListAsync), EmptyPage<ControlPlaneCustomer>())));
        context.Services.AddSingleton(Fake<IControlPlaneInfrastructureService>(
            (nameof(IControlPlaneInfrastructureService.ListAsync), EmptyPage<ControlPlaneCoolifyConnection>())));
        context.Render<MudBlazor.MudPopoverProvider>();
        var proxy = (FocusedServiceProxy<IControlPlaneDeploymentService>)(object)service;

        var page = context.Render(Page("ControlPlaneDeploymentsPage"));
        page.Find("button[aria-label='Review Selected deployment']").Click();

        await Assert.That(proxy.Calls.GetValueOrDefault(
            nameof(IControlPlaneDeploymentService.GetLatestRevisionAsync))).IsEqualTo(0);
        await Assert.That(page.Markup).DoesNotContain("Wrong deployment");
    }

    [Test]
    public async Task Deployments_WrongRevisionOwnerNeverRendersMutationAffordance()
    {
        await using var context = CreateContext();
        var deploymentId = Guid.Parse("01980b25-6400-7000-8000-000000000423");
        var wrongDeploymentId = Guid.Parse("01980b25-6400-7000-8000-000000000424");
        var deployment = Deployment(
            deploymentId,
            "Validated deployment",
            new Dictionary<string, ControlPlaneHalLink>
            {
                [ControlPlaneLinkRelations.LatestRevision] = new(
                    $"/api/event-deployments/{deploymentId}/revisions/latest",
                    "GET")
            });
        var wrongRevision = Revision(
            wrongDeploymentId,
            new Dictionary<string, ControlPlaneHalLink>
            {
                [ControlPlaneLinkRelations.Approve] = new(
                    $"/api/event-deployments/{wrongDeploymentId}/revisions/7/approve",
                    "POST")
            });
        var service = Fake<IControlPlaneDeploymentService>(
            (nameof(IControlPlaneDeploymentService.ListAsync), ControlPlaneResult.Success(
                new ControlPlanePage<ControlPlaneDeployment>(
                    [deployment], 1, 50, 1, 1, ControlPlaneHal.EmptyLinks))),
            (nameof(IControlPlaneDeploymentService.GetAsync), ControlPlaneResult.Success(deployment)),
            (nameof(IControlPlaneDeploymentService.GetLatestRevisionAsync), ControlPlaneResult.Success(wrongRevision)));
        context.Services.AddSingleton(service);
        context.Services.AddSingleton(Fake<IControlPlaneCustomerService>(
            (nameof(IControlPlaneCustomerService.ListAsync), EmptyPage<ControlPlaneCustomer>())));
        context.Services.AddSingleton(Fake<IControlPlaneInfrastructureService>(
            (nameof(IControlPlaneInfrastructureService.ListAsync), EmptyPage<ControlPlaneCoolifyConnection>())));
        context.Render<MudBlazor.MudPopoverProvider>();
        var page = context.Render(Page("ControlPlaneDeploymentsPage"));

        page.Find("button[aria-label='Review Validated deployment']").Click();

        await Assert.That(page.FindAll("button").Count(button =>
            button.TextContent.Trim() is "Approve" or "Provision")).IsEqualTo(0);
        await Assert.That(page.Markup).DoesNotContain("Revision 7 preview");
    }

    [Arguments(ControlPlaneResultKind.Success, "Connection validated.")]
    [Arguments(ControlPlaneResultKind.Conflict, "This resource changed. Refresh it before trying the action again.")]
    [Arguments(ControlPlaneResultKind.Failed, "Validation failed.")]
    [Test]
    public async Task ConnectionValidate_ValidAffordanceDispatchesOnceAndReportsOutcome(
        ControlPlaneResultKind outcome,
        string expectedMessage)
    {
        using var context = CreateContext();
        var connectionId = Guid.Parse("01980b25-6400-7000-8000-000000000421");
        var connection = Connection(
            connectionId,
            new Dictionary<string, ControlPlaneHalLink>
            {
                [ControlPlaneLinkRelations.Validate] = new(
                    $"/api/infrastructure-connections/coolify/{connectionId}/validate",
                    "POST")
            });
        ControlPlaneResult<ControlPlaneCoolifyConnection> validation = outcome == ControlPlaneResultKind.Success
            ? ControlPlaneResult.Success(connection)
            : ControlPlaneResult.Failure<ControlPlaneCoolifyConnection>(
                outcome,
                new ControlPlaneProblem("validation_failed", expectedMessage));
        var service = Fake<IControlPlaneInfrastructureService>(
            (nameof(IControlPlaneInfrastructureService.ListAsync), ControlPlaneResult.Success(
                new ControlPlanePage<ControlPlaneCoolifyConnection>(
                    [connection], 1, 50, 1, 1, ControlPlaneHal.EmptyLinks))),
            (nameof(IControlPlaneInfrastructureService.ValidateAsync), validation));
        context.Services.AddSingleton(service);
        var proxy = (FocusedServiceProxy<IControlPlaneInfrastructureService>)(object)service;

        var page = context.Render(Page("ControlPlaneConnectionsPage"));
        page.FindAll("button").Single(button => button.TextContent.Trim() == "Validate").Click();

        await Assert.That(proxy.Calls[nameof(IControlPlaneInfrastructureService.ValidateAsync)])
            .IsEqualTo(1);
        await Assert.That(proxy.LastArguments[nameof(IControlPlaneInfrastructureService.ValidateAsync)][0])
            .IsEqualTo(connectionId);
        await Assert.That(page.Markup).Contains(expectedMessage);
    }

    [Test]
    public async Task ConnectionValidate_BusyStateRejectsDuplicateDispatch()
    {
        using var context = CreateContext();
        var connectionId = Guid.Parse("01980b25-6400-7000-8000-000000000422");
        var connection = Connection(
            connectionId,
            new Dictionary<string, ControlPlaneHalLink>
            {
                [ControlPlaneLinkRelations.Validate] = new(
                    $"/api/infrastructure-connections/coolify/{connectionId}/validate",
                    "POST")
            });
        var pending = new TaskCompletionSource<ControlPlaneResult<ControlPlaneCoolifyConnection>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var service = Fake<IControlPlaneInfrastructureService>(
            (nameof(IControlPlaneInfrastructureService.ListAsync), ControlPlaneResult.Success(
                new ControlPlanePage<ControlPlaneCoolifyConnection>(
                    [connection], 1, 50, 1, 1, ControlPlaneHal.EmptyLinks))),
            (nameof(IControlPlaneInfrastructureService.ValidateAsync), pending.Task));
        context.Services.AddSingleton(service);
        var proxy = (FocusedServiceProxy<IControlPlaneInfrastructureService>)(object)service;
        var page = context.Render(Page("ControlPlaneConnectionsPage"));
        var button = page.FindAll("button").Single(element => element.TextContent.Trim() == "Validate");

        Task first = button.ClickAsync(new MouseEventArgs());
        await page.FindAll("button")
            .Single(element => element.TextContent.Trim() == "Validate")
            .ClickAsync(new MouseEventArgs());

        await Assert.That(proxy.Calls[nameof(IControlPlaneInfrastructureService.ValidateAsync)])
            .IsEqualTo(1);
        pending.SetResult(ControlPlaneResult.Success(connection));
        await first;
    }

    private static object EmptyPage<T>() =>
        ControlPlaneResult.Success(new ControlPlanePage<T>(
            [], 1, 50, 0, 0, ControlPlaneHal.EmptyLinks));

    private static ControlPlaneCustomer Customer(
        string displayName,
        IReadOnlyDictionary<string, ControlPlaneHalLink> links,
        Guid? id = null)
    {
        var now = new DateTimeOffset(2026, 7, 12, 12, 0, 0, TimeSpan.Zero);
        return new(
            id ?? Guid.CreateVersion7(),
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

    private static ControlPlaneCustomerOperationsSummary CustomerSummary(ControlPlaneCustomer customer) =>
        new(customer, 0, 0, 0, 0, 0, [], [], [], [], [], ControlPlaneHal.EmptyLinks);

    private static ControlPlaneDeployment Deployment(
        Guid id,
        string displayName,
        IReadOnlyDictionary<string, ControlPlaneHalLink> links)
    {
        var now = new DateTimeOffset(2026, 7, 12, 12, 0, 0, TimeSpan.Zero);
        return new(
            id,
            Guid.Parse("01980b25-6400-7000-8000-000000000302"),
            Guid.Parse("01980b25-6400-7000-8000-000000000303"),
            displayName,
            ControlPlaneDeploymentStatus.Draft,
            1,
            new ControlPlaneDeploymentSpecification(
                1,
                ControlPlaneEventDeploymentMode.SingleTenant,
                ControlPlaneInfrastructurePlacement.ExistingManagedResources,
                ControlPlaneReleaseChannel.Stable,
                "1.0.0",
                new Uri("https://event.invalid"),
                "event.invalid",
                null,
                "server",
                "project",
                ControlPlaneResourceProfile.Small,
                ControlPlaneKeycloakMode.Managed,
                null,
                null,
                ControlPlaneStorageMode.LocalPersistent,
                null,
                ControlPlaneEmailMode.Disabled,
                null,
                null,
                ControlPlaneBackupProfile.Standard7Days,
                new ControlPlaneSecretReferences("db", "setup", "client", null, null, null, null, null)),
            now.AddDays(-1),
            now,
            links);
    }

    private static ControlPlaneDeploymentRevision Revision(
        Guid deploymentId,
        IReadOnlyDictionary<string, ControlPlaneHalLink> links)
    {
        var now = new DateTimeOffset(2026, 7, 12, 12, 0, 0, TimeSpan.Zero);
        return new(
            Guid.Parse("01980b25-6400-7000-8000-000000000425"),
            deploymentId,
            7,
            ControlPlaneDeploymentRevisionStatus.Draft,
            "specification-hash",
            "preview-hash",
            false,
            new ControlPlaneDeploymentPreviewDocument(
                "specification-hash",
                ControlPlaneEventDeploymentMode.SingleTenant,
                ControlPlaneInfrastructurePlacement.ExistingManagedResources,
                ControlPlaneDeploymentPreviewRisk.None,
                new ControlPlaneResourceAllocation(
                    ControlPlaneResourceProfile.Small,
                    100,
                    256,
                    100,
                    256,
                    100,
                    256,
                    1,
                    64,
                    7),
                [],
                [],
                [],
                []),
            now,
            null,
            links);
    }

    private static ControlPlaneCoolifyConnection Connection(
        Guid id,
        IReadOnlyDictionary<string, ControlPlaneHalLink> links) =>
        new(
            id,
            new Uri("https://coolify.invalid"),
            "team",
            ControlPlaneInfrastructureConnectionStatus.Enabled,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            [ControlPlaneCoolifyTokenPermission.Read],
            [],
            DateTimeOffset.UtcNow,
            links);

    private static IControlPlaneCustomerService CustomerService(ControlPlaneCustomer customer) =>
        Fake<IControlPlaneCustomerService>(
            (nameof(IControlPlaneCustomerService.GetAsync), ControlPlaneResult.Success(customer)),
            (nameof(IControlPlaneCustomerService.GetOperationsSummaryAsync), ControlPlaneResult.Success(
                CustomerSummary(customer))));

    private static BunitContext CreateContext() => CreateContext(out _);

    private static BunitContext CreateContext(out BunitJSInterop operationRefresh)
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var module = context.JSInterop.SetupModule(
            "./_content/Event.ControlPlane.Client/js/operation-refresh.js");
        operationRefresh = module.SetupModule(invocation => invocation.Identifier == "create");
        context.Services.AddMudServices();
        context.Services.AddSingleton(TimeProvider.System);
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
        public Dictionary<string, int> Calls { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, object?[]> LastArguments { get; } = new(StringComparer.Ordinal);

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(targetMethod);
            Calls[targetMethod.Name] = Calls.GetValueOrDefault(targetMethod.Name) + 1;
            LastArguments[targetMethod.Name] = args ?? [];
            if (!Results.TryGetValue(targetMethod.Name, out var result))
            {
                throw new InvalidOperationException($"The focused fake did not configure {typeof(T).Name}.{targetMethod.Name}.");
            }

            if (targetMethod.ReturnType.IsInstanceOfType(result))
            {
                return result;
            }

            var resultType = targetMethod.ReturnType.GetGenericArguments().Single();
            return FromResult.MakeGenericMethod(resultType).Invoke(null, [result]);
        }
    }
}
