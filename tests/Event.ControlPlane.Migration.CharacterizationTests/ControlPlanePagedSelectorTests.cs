// ABOUTME: Exercises bounded selector paging through the real operator pages and shared house control.
// ABOUTME: Keeps later-page reachability and selected identity independent from mutation authority.

using Bunit;
using Event.ControlPlane.Client.Components.Common;
using Event.ControlPlane.Client.Contracts;
using Event.ControlPlane.Client.Services;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Extensions;

namespace Event.ControlPlane.Migration.CharacterizationTests;

public sealed partial class ControlPlanePageRenderingCharacterizationTests
{
    [Test]
    [Arguments("ControlPlaneDeploymentsPage", "Customer")]
    [Arguments("ControlPlaneDeploymentsPage", "Coolify connection")]
    [Arguments("ControlPlaneFleetPage", "Customer")]
    [Arguments("ControlPlaneOverviewPage", "Instance")]
    [TUnit.Core.Category("BoundedSelectorPaging")]
    public async Task Selectors_ExposeBoundedLaterPages(string pageName, string label)
    {
        await using var context = CreateContext();
        var services = RegisterMatrixServices(context);
        services[typeof(IControlPlanePartnerService)].SetResult(
            nameof(IControlPlanePartnerService.GetContextAsync),
            ControlPlaneResult.Success(new ControlPlanePartnerContext(Partner(), ControlPlaneHal.EmptyLinks)));
        services[typeof(IControlPlaneCustomerService)].SetResult(
            nameof(IControlPlaneCustomerService.ListAsync),
            SelectorPage(Customer("First customer", ControlPlaneHal.EmptyLinks), 101));
        services[typeof(IControlPlaneInfrastructureService)].SetResult(
            nameof(IControlPlaneInfrastructureService.ListAsync),
            SelectorPage(Connection(ConnectionId, ControlPlaneHal.EmptyLinks), 51));
        services[typeof(IControlPlaneDeploymentService)].SetResult(
            nameof(IControlPlaneDeploymentService.ListAsync),
            ControlPlaneResult.Success(new ControlPlanePage<ControlPlaneDeployment>(
                [], 1, 50, 0, 0,
                new Dictionary<string, ControlPlaneHalLink>
                {
                    [ControlPlaneLinkRelations.CreatePreview] = new("/api/event-deployments/preview", "POST")
                })));
        var instance = Instance(ControlPlaneHal.EmptyLinks);
        services[typeof(IControlPlaneManagedInstanceService)].SetResult(
            nameof(IControlPlaneManagedInstanceService.ListAsync),
            SelectorPage(new ControlPlaneManagedEventInstanceSummary(
                instance.Id, instance.CustomerAccountId, instance.DisplayName, instance.EventDeploymentMode,
                instance.Environment, instance.Origin, instance.PublicEndpoint, instance.EventVersion,
                instance.RegistrationState, instance.TrustState, instance.CompatibilityState,
                instance.UpdatedAt, ControlPlaneHal.EmptyLinks), 21, pageSize: 20));
        services[typeof(IControlPlaneManagedInstanceService)].SetResult(
            nameof(IControlPlaneManagedInstanceService.GetAsync), ControlPlaneResult.Success(instance));
        context.Render<MudPopoverProvider>();

        var page = context.Render(Page(pageName));
        if (pageName == "ControlPlaneDeploymentsPage")
        {
            page.Find("button[aria-label='Create deployment preview']").Click();
        }

        await Assert.That(page.FindAll($"button[aria-label='Next {label} page']").Count).IsEqualTo(1);
        var serviceType = label switch
        {
            "Coolify connection" => typeof(IControlPlaneInfrastructureService),
            "Instance" => typeof(IControlPlaneManagedInstanceService),
            _ => typeof(IControlPlaneCustomerService)
        };
        var targetId = Guid.CreateVersion7();
        var lastPage = label == "Customer" ? 3 : 2;
        for (int number = 2; number <= lastPage; number++)
        {
            object result = label switch
            {
                "Coolify connection" => SelectorPage(Connection(targetId, ControlPlaneHal.EmptyLinks), 51, number),
                "Instance" => SelectorPage(new ControlPlaneManagedEventInstanceSummary(
                    targetId, instance.CustomerAccountId, "Later instance", instance.EventDeploymentMode,
                    instance.Environment, instance.Origin, instance.PublicEndpoint, instance.EventVersion,
                    instance.RegistrationState, instance.TrustState, instance.CompatibilityState,
                    instance.UpdatedAt, ControlPlaneHal.EmptyLinks), 21, number, 20),
                _ => SelectorPage(Customer("Later customer", ControlPlaneHal.EmptyLinks, targetId), 101, number)
            };
            services[serviceType].SetResult("ListAsync", result);
            page.Find($"button[aria-label='Next {label} page']").Click();
        }
        var arguments = services[serviceType].LastArguments("ListAsync");
        await Assert.That(arguments[0]).IsEqualTo(lastPage);
        await Assert.That((int)arguments[1]!).IsLessThanOrEqualTo(50);
        object selected = label switch
        {
            "Coolify connection" => ControlPlaneResult.Success(Connection(targetId, ControlPlaneHal.EmptyLinks)),
            "Instance" => ControlPlaneResult.Success(instance with { Id = targetId, DisplayName = "Later instance" }),
            _ => ControlPlaneResult.Success(Customer("Later customer", ControlPlaneHal.EmptyLinks, targetId))
        };
        services[serviceType].SetResult("GetAsync", selected);
        var select = page.FindComponents<MudSelect<Guid?>>().Single(item => item.Instance.Label == label);
        await page.InvokeAsync(() => select.Instance.ValueChanged.InvokeAsync(targetId));
        await Assert.That(select.Instance.GetState(item => item.Value)).IsEqualTo(targetId);
    }

    [Test]
    [TUnit.Core.Category("BoundedSelectorPaging")]
    public async Task PagedSelector_RetainsOnlySelectedIdentityAndClearsRevokedTarget()
    {
        await using var context = CreateContext();
        context.Render<MudPopoverProvider>();
        var first = Customer("Selected customer", ControlPlaneHal.EmptyLinks);
        var later = Customer("Later customer", ControlPlaneHal.EmptyLinks);
        Guid? selectedId = first.Id;
        bool allowed = true;
        var selector = context.Render<ControlPlanePagedSelector<ControlPlaneCustomer>>(parameters => parameters
            .Add(item => item.Label, "Customer")
            .Add(item => item.Value, first.Id)
            .Add(item => item.ValueChanged, id => selectedId = id)
            .Add(item => item.ItemId, item => item.Id)
            .Add(item => item.ItemLabel, item => item.DisplayName)
            .Add(item => item.ValidateSelection, (_, _) => Task.FromResult(allowed))
            .Add(item => item.LoadPage, (number, _, _) => Task.FromResult(
                SelectorPage(number == 1 ? first : later, 101, number))));

        selector.Find("button[aria-label='Next Customer page']").Click();
        await Assert.That(selectedId).IsEqualTo(first.Id);
        await Assert.That(selector.FindComponents<MudSelectItem<Guid?>>().Count).IsEqualTo(2);
        await Assert.That(selector.Markup).Contains("Selected customer");
        allowed = false;
        selector.Find("button[aria-label='Refresh Customer choices']").Click();
        await Assert.That(selectedId).IsNull();
        await Assert.That(selector.FindComponents<MudSelectItem<Guid?>>().Count).IsEqualTo(1);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [TUnit.Core.Category("BoundedSelectorPaging")]
    public async Task PagedSelector_CancelsSupersededOrDisposedReadAndRejectsLateResult(bool dispose)
    {
        await using var context = CreateContext();
        context.Render<MudPopoverProvider>();
        var pending = new TaskCompletionSource<ControlPlaneResult<ControlPlanePage<ControlPlaneCustomer>>>();
        CancellationToken requested = default;
        int calls = 0;
        var current = Customer("Current result", ControlPlaneHal.EmptyLinks);
        var stale = Customer("Stale result", ControlPlaneHal.EmptyLinks);
        var selector = context.Render<ControlPlanePagedSelector<ControlPlaneCustomer>>(parameters => parameters
            .Add(item => item.Label, "Customer")
            .Add(item => item.ItemId, item => item.Id)
            .Add(item => item.ItemLabel, item => item.DisplayName)
            .Add(item => item.ValidateSelection, (_, _) => Task.FromResult(true))
            .Add(item => item.LoadPage, (_, _, token) =>
            {
                if (++calls == 1) { requested = token; return pending.Task; }
                return Task.FromResult(SelectorPage(current, 1));
            }));

        if (dispose) await selector.InvokeAsync(selector.Instance.Dispose);
        else selector.Find("button[aria-label='Refresh Customer choices']").Click();
        await Assert.That(requested.IsCancellationRequested).IsTrue();
        await selector.InvokeAsync(() => pending.SetResult(SelectorPage(stale, 1)));
        await Assert.That(selector.Markup).DoesNotContain("Stale result");
        if (!dispose)
        {
            await Assert.That(selector.FindComponents<MudSelect<Guid?>>().Single().Instance.Disabled).IsFalse();
            var items = selector.FindComponents<MudSelectItem<Guid?>>();
            await Assert.That(items.Count).IsEqualTo(1);
            await Assert.That(items.Single().Instance.Value).IsEqualTo(current.Id);
        }
    }

    [Test]
    [TUnit.Core.Category("BoundedSelectorPaging")]
    public async Task PagedSelector_NetworkFailureClearsTargetAndAllowsBoundedRetry()
    {
        await using var context = CreateContext();
        context.Render<MudPopoverProvider>();
        var customer = Customer("Recovered customer", ControlPlaneHal.EmptyLinks);
        Guid? selectedId = customer.Id;
        int calls = 0;
        var selector = context.Render<ControlPlanePagedSelector<ControlPlaneCustomer>>(parameters => parameters
            .Add(item => item.Label, "Customer")
            .Add(item => item.Value, customer.Id)
            .Add(item => item.ValueChanged, id => selectedId = id)
            .Add(item => item.ItemId, item => item.Id)
            .Add(item => item.ItemLabel, item => item.DisplayName)
            .Add(item => item.ValidateSelection, (_, _) => Task.FromResult(true))
            .Add(item => item.LoadPage, (_, size, _) =>
            {
                if (++calls == 1) throw new HttpRequestException("secret-provider-canary");
                return Task.FromResult(SelectorPage(customer, 1));
            }));

        await Assert.That(selectedId).IsNull();
        await Assert.That(selector.Find("[role='alert']").TextContent).Contains("unavailable");
        await Assert.That(selector.Markup).DoesNotContain("secret-provider-canary");
        selector.Find("button[aria-label='Refresh Customer choices']").Click();
        await Assert.That(selector.FindComponents<MudSelect<Guid?>>().Single().Instance.Disabled).IsFalse();
        await Assert.That(calls).IsEqualTo(2);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [TUnit.Core.Category("BoundedSelectorPaging")]
    public async Task PagedSelector_ChangedParentValueRejectsPendingSelection(bool fail)
    {
        await using var context = CreateContext();
        context.Render<MudPopoverProvider>();
        var first = Customer("First customer", ControlPlaneHal.EmptyLinks);
        var later = Customer("Later customer", ControlPlaneHal.EmptyLinks);
        var pending = new TaskCompletionSource<bool>();
        int changes = 0;
        var selector = context.Render<ControlPlanePagedSelector<ControlPlaneCustomer>>(parameters => parameters
            .Add(item => item.Label, "Customer")
            .Add(item => item.Value, first.Id)
            .Add(item => item.ValueChanged, _ => changes++)
            .Add(item => item.ItemId, item => item.Id)
            .Add(item => item.ItemLabel, item => item.DisplayName)
            .Add(item => item.ValidateSelection, (id, _) => id == later.Id ? pending.Task : Task.FromResult(true))
            .Add(item => item.LoadPage, (_, _, _) => Task.FromResult(ControlPlaneResult.Success(
                new ControlPlanePage<ControlPlaneCustomer>([first, later], 1, 50, 2, 1, ControlPlaneHal.EmptyLinks)))));
        var select = selector.FindComponent<MudSelect<Guid?>>();
        Task? selection = null;
        await selector.InvokeAsync(() => { selection = select.Instance.ValueChanged.InvokeAsync(later.Id); });
        selector.Render(parameters => parameters.Add(item => item.Value, (Guid?)null));
        await selector.InvokeAsync(() =>
        {
            if (fail) pending.SetException(new HttpRequestException("stale-provider-canary"));
            else pending.SetResult(true);
        });
        await selection!;

        await Assert.That(changes).IsEqualTo(0);
        await Assert.That(select.Instance.Disabled).IsFalse();
        await Assert.That(select.Instance.GetState(item => item.Value)).IsNull();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [TUnit.Core.Category("BoundedSelectorPaging")]
    public async Task PagedSelector_ChangedParentValueRejectsPendingReadValidation(bool fail)
    {
        await using var context = CreateContext();
        context.Render<MudPopoverProvider>();
        var first = Customer("First customer", ControlPlaneHal.EmptyLinks);
        var later = Customer("Later customer", ControlPlaneHal.EmptyLinks);
        var pending = new TaskCompletionSource<bool>();
        int validations = 0;
        int changes = 0;
        var selector = context.Render<ControlPlanePagedSelector<ControlPlaneCustomer>>(parameters => parameters
            .Add(item => item.Label, "Customer")
            .Add(item => item.Value, first.Id)
            .Add(item => item.ValueChanged, _ => changes++)
            .Add(item => item.ItemId, item => item.Id)
            .Add(item => item.ItemLabel, item => item.DisplayName)
            .Add(item => item.ValidateSelection, (_, _) => ++validations == 1 ? Task.FromResult(true) : pending.Task)
            .Add(item => item.LoadPage, (_, _, _) => Task.FromResult(ControlPlaneResult.Success(
                new ControlPlanePage<ControlPlaneCustomer>([first, later], 1, 50, 2, 1, ControlPlaneHal.EmptyLinks)))));

        selector.Find("button[aria-label='Refresh Customer choices']").Click();
        selector.Render(parameters => parameters.Add(item => item.Value, later.Id));
        await selector.InvokeAsync(() =>
        {
            if (fail) pending.SetException(new HttpRequestException("stale-provider-canary"));
            else pending.SetResult(false);
        });
        await Assert.That(changes).IsEqualTo(0);
        await Assert.That(selector.FindComponent<MudSelect<Guid?>>().Instance.Disabled).IsFalse();
        await Assert.That(selector.FindComponent<MudSelect<Guid?>>().Instance.GetState(item => item.Value)).IsEqualTo(later.Id);
        await Assert.That(selector.FindAll("[role='alert']").Count).IsEqualTo(0);
        await Assert.That(selector.Markup).DoesNotContain("stale-provider-canary");
    }

    private static ControlPlaneResult<ControlPlanePage<T>> SelectorPage<T>(T item, long total, int number = 1, int pageSize = 50) =>
        ControlPlaneResult.Success(new ControlPlanePage<T>(
            [item], number, pageSize, total, (int)((total + pageSize - 1) / pageSize), ControlPlaneHal.EmptyLinks));
}
