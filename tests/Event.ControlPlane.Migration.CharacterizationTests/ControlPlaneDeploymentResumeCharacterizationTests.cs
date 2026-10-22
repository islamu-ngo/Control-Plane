// ABOUTME: Proves deployment selection rediscovers direct provisioning work through exact HAL targets.
// ABOUTME: Keeps resumed terminal state visible and rejects hostile or cross-deployment operation responses.

using Bunit;
using Event.ControlPlane.Client.Contracts;
using Event.ControlPlane.Client.Pages.Deployments;
using Event.ControlPlane.Client.Services;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;

namespace Event.ControlPlane.Migration.CharacterizationTests;

public sealed partial class ControlPlanePageRenderingCharacterizationTests
{
    [Test]
    public async Task Deployments_FreshSelectionFollowsLatestOperationAndPollsItsSelfLink()
    {
        await using var context = CreateContext();
        var deploymentId = Guid.Parse("01980b25-6400-7000-8000-000000000440");
        var operationId = Guid.Parse("01980b25-6400-7000-8000-000000000441");
        var deployment = Deployment(
            deploymentId,
            "Resumable deployment",
            new Dictionary<string, ControlPlaneHalLink>
            {
                [ControlPlaneLinkRelations.LatestRevision] = new(
                    $"/api/event-deployments/{deploymentId}/revisions/latest",
                    "GET"),
                [ControlPlaneLinkRelations.LatestOperation] = new(
                    $"/api/event-deployments/{deploymentId}/operations/latest",
                    "GET")
            });
        var revision = Revision(deploymentId, ControlPlaneHal.EmptyLinks);
        var operation = Operation(
            operationId,
            deploymentId,
            ControlPlaneProvisioningOperationStatus.Succeeded,
            new Dictionary<string, ControlPlaneHalLink>
            {
                [ControlPlaneLinkRelations.Self] = new($"/api/operations/{operationId}", "GET")
            });
        var service = Fake<IControlPlaneDeploymentService>(
            (nameof(IControlPlaneDeploymentService.ListAsync), ControlPlaneResult.Success(
                new ControlPlanePage<ControlPlaneDeployment>(
                    [deployment], 1, 50, 1, 1, ControlPlaneHal.EmptyLinks))),
            (nameof(IControlPlaneDeploymentService.GetAsync), ControlPlaneResult.Success(deployment)),
            (nameof(IControlPlaneDeploymentService.GetLatestRevisionAsync), ControlPlaneResult.Success(revision)),
            (nameof(IControlPlaneDeploymentService.GetLatestOperationAsync), ControlPlaneResult.Success(operation)),
            (nameof(IControlPlaneDeploymentService.GetOperationAsync), ControlPlaneResult.Success(operation)));
        context.Services.AddSingleton(service);
        context.Services.AddSingleton(Fake<IControlPlaneCustomerService>(
            (nameof(IControlPlaneCustomerService.ListAsync), EmptyPage<ControlPlaneCustomer>())));
        context.Services.AddSingleton(Fake<IControlPlaneInfrastructureService>(
            (nameof(IControlPlaneInfrastructureService.ListAsync), EmptyPage<ControlPlaneCoolifyConnection>())));
        context.Render<MudBlazor.MudPopoverProvider>();
        var proxy = (FocusedServiceProxy<IControlPlaneDeploymentService>)(object)service;

        var page = context.Render(Page("ControlPlaneDeploymentsPage"));
        page.Find("button[aria-label='Review Resumable deployment']").Click();

        await Assert.That(proxy.Calls[nameof(IControlPlaneDeploymentService.GetLatestOperationAsync)])
            .IsEqualTo(1);
        await Assert.That(page.Markup).Contains("Provisioning operation");
        await Assert.That(page.Markup).Contains("Succeeded");
        page.Find("button[aria-label='Refresh provisioning operation']").Click();
        await Assert.That(proxy.Calls[nameof(IControlPlaneDeploymentService.GetOperationAsync)])
            .IsEqualTo(1);
    }

    [Test]
    [TUnit.Core.Category("OperationRefreshAuthority")]
    public async Task Deployments_FreshInboundCallbackRefreshesUntilTerminalWithoutServerTimerOrReplay()
    {
        await using var context = CreateContext(out var scheduler);
        var timeProvider = new ManualPollingTimeProvider();
        context.Services.AddSingleton<TimeProvider>(timeProvider);
        var deploymentId = Guid.Parse("01980b25-6400-7000-8000-000000000445");
        var operationId = Guid.Parse("01980b25-6400-7000-8000-000000000446");
        var deployment = Deployment(
            deploymentId,
            "Polling deployment",
            new Dictionary<string, ControlPlaneHalLink>
            {
                [ControlPlaneLinkRelations.LatestRevision] = new(
                    $"/api/event-deployments/{deploymentId}/revisions/latest",
                    "GET"),
                [ControlPlaneLinkRelations.LatestOperation] = new(
                    $"/api/event-deployments/{deploymentId}/operations/latest",
                    "GET")
            });
        var revision = Revision(deploymentId, ControlPlaneHal.EmptyLinks);
        var activeOperation = Operation(
            operationId,
            deploymentId,
            ControlPlaneProvisioningOperationStatus.Running,
            new Dictionary<string, ControlPlaneHalLink>
            {
                [ControlPlaneLinkRelations.Self] = new($"/api/operations/{operationId}", "GET")
            });
        var terminalOperation = Operation(
            operationId,
            deploymentId,
            ControlPlaneProvisioningOperationStatus.Succeeded,
            activeOperation.Links);
        var service = Fake<IControlPlaneDeploymentService>(
            (nameof(IControlPlaneDeploymentService.ListAsync), ControlPlaneResult.Success(
                new ControlPlanePage<ControlPlaneDeployment>(
                    [deployment], 1, 50, 1, 1, ControlPlaneHal.EmptyLinks))),
            (nameof(IControlPlaneDeploymentService.GetAsync), ControlPlaneResult.Success(deployment)),
            (nameof(IControlPlaneDeploymentService.GetLatestRevisionAsync), ControlPlaneResult.Success(revision)),
            (nameof(IControlPlaneDeploymentService.GetLatestOperationAsync), ControlPlaneResult.Success(activeOperation)),
            (nameof(IControlPlaneDeploymentService.GetOperationAsync), ControlPlaneResult.Success(terminalOperation)));
        context.Services.AddSingleton(service);
        context.Services.AddSingleton(Fake<IControlPlaneCustomerService>(
            (nameof(IControlPlaneCustomerService.ListAsync), EmptyPage<ControlPlaneCustomer>())));
        context.Services.AddSingleton(Fake<IControlPlaneInfrastructureService>(
            (nameof(IControlPlaneInfrastructureService.ListAsync), EmptyPage<ControlPlaneCoolifyConnection>())));
        context.Render<MudPopoverProvider>();
        var proxy = (FocusedServiceProxy<IControlPlaneDeploymentService>)(object)service;

        var page = context.Render(Page("ControlPlaneDeploymentsPage"));
        page.Find("button[aria-label='Review Polling deployment']").Click();

        await Assert.That(timeProvider.PendingDelayCount).IsEqualTo(0);
        await Assert.That(timeProvider.LastDelay).IsNull();
        await Assert.That(proxy.Calls.GetValueOrDefault(
            nameof(IControlPlaneDeploymentService.GetOperationAsync))).IsEqualTo(0);
        var component = page.FindComponent<ControlPlaneDeploymentsPage>().Instance;
        long generation = (long)scheduler.Invocations.Last(call => call.Identifier == "watch").Arguments.Single()!;
        bool keepRefreshing = await page.InvokeAsync(() => component.RefreshOperationFromBrowserAsync(generation));
        await Assert.That(keepRefreshing).IsFalse();
        await Assert.That(proxy.Calls.GetValueOrDefault(
            nameof(IControlPlaneDeploymentService.GetOperationAsync))).IsEqualTo(1);
        await Assert.That(page.Markup).Contains("Succeeded");
        await Assert.That(await page.InvokeAsync(() => component.RefreshOperationFromBrowserAsync(generation)))
            .IsFalse();

        await Assert.That(timeProvider.PendingDelayCount).IsEqualTo(0);
        await Assert.That(proxy.Calls.GetValueOrDefault(
            nameof(IControlPlaneDeploymentService.ProvisionAsync))).IsEqualTo(0);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [TUnit.Core.Category("OperationRefreshAuthority")]
    public async Task Deployments_ClosingOrDisposingCancelsOneInFlightRefreshAndRejectsItsCompletion(bool dispose)
    {
        await using var context = CreateContext(out var scheduler);
        var timeProvider = new ManualPollingTimeProvider();
        context.Services.AddSingleton<TimeProvider>(timeProvider);
        var deploymentId = Guid.Parse("01980b25-6400-7000-8000-000000000447");
        var operationId = Guid.Parse("01980b25-6400-7000-8000-000000000448");
        var deployment = Deployment(
            deploymentId,
            "Superseded deployment",
            new Dictionary<string, ControlPlaneHalLink>
            {
                [ControlPlaneLinkRelations.LatestRevision] = new(
                    $"/api/event-deployments/{deploymentId}/revisions/latest",
                    "GET"),
                [ControlPlaneLinkRelations.LatestOperation] = new(
                    $"/api/event-deployments/{deploymentId}/operations/latest",
                    "GET")
            });
        var operation = Operation(
            operationId,
            deploymentId,
            ControlPlaneProvisioningOperationStatus.Running,
            new Dictionary<string, ControlPlaneHalLink>
            {
                [ControlPlaneLinkRelations.Self] = new($"/api/operations/{operationId}", "GET")
            });
        var pendingPoll = new TaskCompletionSource<ControlPlaneResult<ControlPlaneProvisioningOperation>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var service = Fake<IControlPlaneDeploymentService>(
            (nameof(IControlPlaneDeploymentService.ListAsync), ControlPlaneResult.Success(
                new ControlPlanePage<ControlPlaneDeployment>(
                    [deployment], 1, 50, 1, 1, ControlPlaneHal.EmptyLinks))),
            (nameof(IControlPlaneDeploymentService.GetAsync), ControlPlaneResult.Success(deployment)),
            (nameof(IControlPlaneDeploymentService.GetLatestRevisionAsync), ControlPlaneResult.Success(
                Revision(deploymentId, ControlPlaneHal.EmptyLinks))),
            (nameof(IControlPlaneDeploymentService.GetLatestOperationAsync), ControlPlaneResult.Success(operation)),
            (nameof(IControlPlaneDeploymentService.GetOperationAsync), pendingPoll.Task));
        context.Services.AddSingleton(service);
        context.Services.AddSingleton(Fake<IControlPlaneCustomerService>(
            (nameof(IControlPlaneCustomerService.ListAsync), EmptyPage<ControlPlaneCustomer>())));
        context.Services.AddSingleton(Fake<IControlPlaneInfrastructureService>(
            (nameof(IControlPlaneInfrastructureService.ListAsync), EmptyPage<ControlPlaneCoolifyConnection>())));
        context.Render<MudPopoverProvider>();
        var proxy = (FocusedServiceProxy<IControlPlaneDeploymentService>)(object)service;

        var page = context.Render(Page("ControlPlaneDeploymentsPage"));
        page.Find("button[aria-label='Review Superseded deployment']").Click();
        var component = page.FindComponent<ControlPlaneDeploymentsPage>().Instance;
        long generation = (long)scheduler.Invocations.Last(call => call.Identifier == "watch").Arguments.Single()!;
        Task<bool>? refresh = null;
        await page.InvokeAsync(() => { refresh = component.RefreshOperationFromBrowserAsync(generation); });
        await Assert.That(proxy.Calls.GetValueOrDefault(
            nameof(IControlPlaneDeploymentService.GetOperationAsync))).IsEqualTo(1);
        await Assert.That(await page.InvokeAsync(() => component.RefreshOperationFromBrowserAsync(generation)))
            .IsTrue();
        page.Find("button[aria-label='Refresh provisioning operation']").Click();
        await Assert.That(proxy.Calls.GetValueOrDefault(
            nameof(IControlPlaneDeploymentService.GetOperationAsync))).IsEqualTo(1);
        var cancellation = (CancellationToken)proxy.LastArguments[
            nameof(IControlPlaneDeploymentService.GetOperationAsync)][1]!;
        if (dispose)
        {
            await page.InvokeAsync(() => component.DisposeAsync().AsTask());
        }
        else
        {
            page.Find("button[aria-label='Close deployment details']").Click();
        }

        await Assert.That(cancellation.IsCancellationRequested).IsTrue();
        pendingPoll.SetResult(ControlPlaneResult.Success(Operation(
            operationId,
            deploymentId,
            ControlPlaneProvisioningOperationStatus.Succeeded,
            operation.Links)));

        await Assert.That(await refresh!).IsFalse();
        await Assert.That(await page.InvokeAsync(() => component.RefreshOperationFromBrowserAsync(generation)))
            .IsFalse();
        await Assert.That(page.Markup).DoesNotContain("Succeeded");
        if (!dispose)
        {
            await Assert.That(page.Markup).DoesNotContain("Provisioning operation");
        }
        await Assert.That(timeProvider.PendingDelayCount).IsEqualTo(0);
    }

    [Test]
    public async Task Deployments_HostileLatestOperationLinkNeverDispatchesOrDisplaysWork()
    {
        await using var context = CreateContext();
        var deploymentId = Guid.Parse("01980b25-6400-7000-8000-000000000442");
        var deployment = Deployment(
            deploymentId,
            "Fenced deployment",
            new Dictionary<string, ControlPlaneHalLink>
            {
                [ControlPlaneLinkRelations.LatestRevision] = new(
                    $"/api/event-deployments/{deploymentId}/revisions/latest",
                    "GET"),
                [ControlPlaneLinkRelations.LatestOperation] = new(
                    "/api/event-deployments/01980b25-6400-7000-8000-000000000499/operations/latest",
                    "GET")
            });
        var service = Fake<IControlPlaneDeploymentService>(
            (nameof(IControlPlaneDeploymentService.ListAsync), ControlPlaneResult.Success(
                new ControlPlanePage<ControlPlaneDeployment>(
                    [deployment], 1, 50, 1, 1, ControlPlaneHal.EmptyLinks))),
            (nameof(IControlPlaneDeploymentService.GetAsync), ControlPlaneResult.Success(deployment)),
            (nameof(IControlPlaneDeploymentService.GetLatestRevisionAsync), ControlPlaneResult.Success(
                Revision(deploymentId, ControlPlaneHal.EmptyLinks))));
        context.Services.AddSingleton(service);
        context.Services.AddSingleton(Fake<IControlPlaneCustomerService>(
            (nameof(IControlPlaneCustomerService.ListAsync), EmptyPage<ControlPlaneCustomer>())));
        context.Services.AddSingleton(Fake<IControlPlaneInfrastructureService>(
            (nameof(IControlPlaneInfrastructureService.ListAsync), EmptyPage<ControlPlaneCoolifyConnection>())));
        context.Render<MudBlazor.MudPopoverProvider>();
        var proxy = (FocusedServiceProxy<IControlPlaneDeploymentService>)(object)service;

        var page = context.Render(Page("ControlPlaneDeploymentsPage"));
        page.Find("button[aria-label='Review Fenced deployment']").Click();

        await Assert.That(proxy.Calls.GetValueOrDefault(
            nameof(IControlPlaneDeploymentService.GetLatestOperationAsync))).IsEqualTo(0);
        await Assert.That(page.Markup).DoesNotContain("Provisioning operation");
    }

    [Test]
    public async Task Deployments_FreshSelectionCanCancelRediscoveredActiveOperation()
    {
        await using var context = CreateContext();
        var deploymentId = Guid.Parse("01980b25-6400-7000-8000-000000000443");
        var operationId = Guid.Parse("01980b25-6400-7000-8000-000000000444");
        var deployment = Deployment(
            deploymentId,
            "Active deployment",
            new Dictionary<string, ControlPlaneHalLink>
            {
                [ControlPlaneLinkRelations.LatestRevision] = new(
                    $"/api/event-deployments/{deploymentId}/revisions/latest",
                    "GET"),
                [ControlPlaneLinkRelations.LatestOperation] = new(
                    $"/api/event-deployments/{deploymentId}/operations/latest",
                    "GET")
            });
        var revision = Revision(deploymentId, ControlPlaneHal.EmptyLinks);
        var operation = Operation(
            operationId,
            deploymentId,
            ControlPlaneProvisioningOperationStatus.Running,
            new Dictionary<string, ControlPlaneHalLink>
            {
                [ControlPlaneLinkRelations.Self] = new($"/api/operations/{operationId}", "GET"),
                [ControlPlaneLinkRelations.Cancel] = new($"/api/operations/{operationId}/cancel", "POST")
            });
        var service = Fake<IControlPlaneDeploymentService>(
            (nameof(IControlPlaneDeploymentService.ListAsync), ControlPlaneResult.Success(
                new ControlPlanePage<ControlPlaneDeployment>(
                    [deployment], 1, 50, 1, 1, ControlPlaneHal.EmptyLinks))),
            (nameof(IControlPlaneDeploymentService.GetAsync), ControlPlaneResult.Success(deployment)),
            (nameof(IControlPlaneDeploymentService.GetLatestRevisionAsync), ControlPlaneResult.Success(revision)),
            (nameof(IControlPlaneDeploymentService.GetLatestOperationAsync), ControlPlaneResult.Success(operation)),
            (nameof(IControlPlaneDeploymentService.CancelOperationAsync), ControlPlaneResult.Success(operation)));
        context.Services.AddSingleton(service);
        context.Services.AddSingleton(Fake<IControlPlaneCustomerService>(
            (nameof(IControlPlaneCustomerService.ListAsync), EmptyPage<ControlPlaneCustomer>())));
        context.Services.AddSingleton(Fake<IControlPlaneInfrastructureService>(
            (nameof(IControlPlaneInfrastructureService.ListAsync), EmptyPage<ControlPlaneCoolifyConnection>())));
        context.Services.AddSingleton<IDialogService>(AcceptedDialogService());
        context.Render<MudPopoverProvider>();
        var proxy = (FocusedServiceProxy<IControlPlaneDeploymentService>)(object)service;

        var page = context.Render(Page("ControlPlaneDeploymentsPage"));
        page.Find("button[aria-label='Review Active deployment']").Click();
        page.Find("button[aria-label='Cancel provisioning operation']").Click();

        await Assert.That(proxy.Calls[nameof(IControlPlaneDeploymentService.CancelOperationAsync)])
            .IsEqualTo(1);
        await Assert.That(page.Markup).Contains("Provisioning cancellation requested.");
    }

    private static ControlPlaneProvisioningOperation Operation(
        Guid id,
        Guid deploymentId,
        ControlPlaneProvisioningOperationStatus status,
        IReadOnlyDictionary<string, ControlPlaneHalLink> links)
    {
        var now = new DateTimeOffset(2026, 7, 19, 12, 0, 0, TimeSpan.Zero);
        return new(
            id,
            deploymentId,
            null,
            ControlPlaneProvisioningOperationKind.Provision,
            status,
            1,
            7,
            new string('1', 64),
            new string('2', 64),
            null,
            "completed",
            ControlPlaneOperationReconciliationStatus.InSync,
            null,
            null,
            null,
            now.AddMinutes(-5),
            now,
            status == ControlPlaneProvisioningOperationStatus.Succeeded ? now : null,
            [],
            links);
    }

    private sealed class ManualPollingTimeProvider : TimeProvider
    {
        private readonly Queue<ManualTimer> _timers = [];

        public TimeSpan? LastDelay { get; private set; }

        public int PendingDelayCount
        {
            get
            {
                lock (_timers)
                {
                    return _timers.Count(timer => !timer.IsDisposed);
                }
            }
        }

        public override ITimer CreateTimer(
            TimerCallback callback,
            object? state,
            TimeSpan dueTime,
            TimeSpan period)
        {
            var timer = new ManualTimer(callback, state);
            lock (_timers)
            {
                LastDelay = dueTime;
                _timers.Enqueue(timer);
            }

            return timer;
        }

        public bool AdvanceNext()
        {
            lock (_timers)
            {
                while (_timers.TryDequeue(out var timer))
                {
                    if (timer.Fire())
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private sealed class ManualTimer(TimerCallback callback, object? state) : ITimer
        {
            private int _disposed;

            public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

            public bool Change(TimeSpan dueTime, TimeSpan period) => !IsDisposed;

            public bool Fire()
            {
                if (Interlocked.Exchange(ref _disposed, 1) != 0)
                {
                    return false;
                }

                callback(state);
                return true;
            }

            public void Dispose() => Interlocked.Exchange(ref _disposed, 1);

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
