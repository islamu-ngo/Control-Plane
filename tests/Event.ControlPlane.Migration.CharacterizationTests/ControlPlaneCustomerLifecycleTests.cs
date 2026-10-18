// ABOUTME: Drives customer-detail loads and mutations with controllable tasks through the real Blazor page.
// ABOUTME: Proves stale route work, duplicate commands, and partial failures cannot corrupt operator state.

using System.Reflection;
using Bunit;
using Event.ControlPlane.Client;
using Event.ControlPlane.Client.Contracts;
using Event.ControlPlane.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;

namespace Event.ControlPlane.Migration.CharacterizationTests;

public sealed partial class ControlPlanePageRenderingCharacterizationTests
{
    [Test]
    public async Task CustomerDetail_KeepsOneHeadingAcrossLoadingFailurePartialAndSuccess()
    {
        using var loadingContext = CreateContext();
        var loadingService = new CustomerLifecycleService();
        loadingService.EnqueueLoad(Pending<ControlPlaneResult<ControlPlaneCustomer>>().Task);
        loadingService.EnqueueSummary(Pending<ControlPlaneResult<ControlPlaneCustomerOperationsSummary>>().Task);
        loadingContext.Services.AddSingleton<IControlPlaneCustomerService>(loadingService);
        var loading = RenderCustomer(loadingContext, Guid.CreateVersion7());
        await AssertSingleHeadingAsync(loading, "Customer");

        using var failureContext = CreateContext();
        var failureService = new CustomerLifecycleService();
        failureService.EnqueueLoad(ControlPlaneResult.Failure<ControlPlaneCustomer>(
            ControlPlaneResultKind.NotFound,
            new ControlPlaneProblem("not_found", "Customer not found.")));
        failureService.EnqueueSummary(ControlPlaneResult.Failure<ControlPlaneCustomerOperationsSummary>(
            ControlPlaneResultKind.NotFound,
            new ControlPlaneProblem("not_found", "Summary not found.")));
        failureContext.Services.AddSingleton<IControlPlaneCustomerService>(failureService);
        var failure = RenderCustomer(failureContext, Guid.CreateVersion7());
        await AssertSingleHeadingAsync(failure, "Customer");
        await Assert.That(failure.Markup).Contains("Customer not found.");

        using var partialContext = CreateContext();
        var partialCustomer = Customer("Partial customer", ControlPlaneHal.EmptyLinks);
        var partialService = new CustomerLifecycleService();
        partialService.EnqueueLoad(ControlPlaneResult.Success(partialCustomer));
        partialService.EnqueueSummary(ControlPlaneResult.Failure<ControlPlaneCustomerOperationsSummary>(
            ControlPlaneResultKind.Failed,
            new ControlPlaneProblem("summary_unavailable", "Summary dependency unavailable.")));
        partialContext.Services.AddSingleton<IControlPlaneCustomerService>(partialService);
        var partial = RenderCustomer(partialContext, partialCustomer.Id);
        await AssertSingleHeadingAsync(partial, "Partial customer");
        await Assert.That(partial.Markup).Contains("Summary dependency unavailable.");
        await Assert.That(partial.Markup).Contains("Customer operation summary unavailable");

        using var successContext = CreateContext();
        var successCustomer = Customer("Complete customer", ControlPlaneHal.EmptyLinks);
        var successService = new CustomerLifecycleService();
        successService.EnqueueLoad(ControlPlaneResult.Success(successCustomer));
        successService.EnqueueSummary(ControlPlaneResult.Success(CustomerSummary(successCustomer)));
        successContext.Services.AddSingleton<IControlPlaneCustomerService>(successService);
        var success = RenderCustomer(successContext, successCustomer.Id);
        await AssertSingleHeadingAsync(success, "Complete customer");
        await Assert.That(success.Markup).Contains("Recent operations");
    }

    [Test]
    public async Task CustomerDetail_DelayedPreviousLoadCannotOverwriteCurrentRoute()
    {
        using var context = CreateContext();
        var customerA = Customer("Customer A", ControlPlaneHal.EmptyLinks);
        var customerB = Customer("Customer B", ControlPlaneHal.EmptyLinks);
        var customerAResult = Pending<ControlPlaneResult<ControlPlaneCustomer>>();
        var summaryAResult = Pending<ControlPlaneResult<ControlPlaneCustomerOperationsSummary>>();
        var customerBResult = Pending<ControlPlaneResult<ControlPlaneCustomer>>();
        var summaryBResult = Pending<ControlPlaneResult<ControlPlaneCustomerOperationsSummary>>();
        var service = new CustomerLifecycleService();
        service.EnqueueLoad(customerAResult.Task);
        service.EnqueueSummary(summaryAResult.Task);
        service.EnqueueLoad(customerBResult.Task);
        service.EnqueueSummary(summaryBResult.Task);
        context.Services.AddSingleton<IControlPlaneCustomerService>(service);

        var page = RenderCustomer(context, customerA.Id);
        page.Render(customerB.Id);

        await Assert.That(service.LoadTokens[0].IsCancellationRequested).IsTrue();
        await Assert.That(service.SummaryTokens[0].IsCancellationRequested).IsTrue();

        customerBResult.SetResult(ControlPlaneResult.Success(customerB));
        summaryBResult.SetResult(ControlPlaneResult.Success(CustomerSummary(customerB)));
        await page.WaitForStateAsync(() => page.Markup.Contains("Customer B", StringComparison.Ordinal));

        customerAResult.SetResult(ControlPlaneResult.Success(customerA));
        summaryAResult.SetResult(ControlPlaneResult.Success(CustomerSummary(customerA)));
        await Task.Yield();

        await AssertSingleHeadingAsync(page, "Customer B");
        await Assert.That(page.Markup).DoesNotContain("Customer A");
    }

    [Test]
    public async Task CustomerDetail_ChangedContextDuringConfirmationBlocksDispatch()
    {
        using var context = CreateContext();
        var archiveCustomer = CustomerWithRelation("Archive A", ControlPlaneLinkRelations.Archive);
        var replacement = Customer("Customer B", ControlPlaneHal.EmptyLinks);
        var service = new CustomerLifecycleService();
        service.EnqueueSuccessfulLoad(archiveCustomer);
        service.EnqueueSuccessfulLoad(replacement);
        context.Services.AddSingleton<IControlPlaneCustomerService>(service);
        var dialog = DeferredDialogService.Create();
        context.Services.AddSingleton<IDialogService>(dialog.Service);
        var page = RenderCustomer(context, archiveCustomer.Id);

        Task click = ArchiveButton(page).ClickAsync(new MouseEventArgs());
        await page.WaitForStateAsync(() => dialog.ShowCount == 1);
        page.Render(replacement.Id);
        await page.WaitForStateAsync(() => page.Markup.Contains("Customer B", StringComparison.Ordinal));
        dialog.Complete(accepted: true);
        await click;

        await Assert.That(service.ArchiveCalls).IsEqualTo(0);
    }

    [Test]
    public async Task CustomerDetail_DuplicateArchiveClickConfirmsAndDispatchesOnce()
    {
        using var context = CreateContext();
        var customer = CustomerWithRelation("Archive once", ControlPlaneLinkRelations.Archive);
        var service = new CustomerLifecycleService();
        service.EnqueueSuccessfulLoad(customer);
        service.EnqueueSuccessfulLoad(customer);
        service.ArchiveResult = Task.FromResult(ControlPlaneResult.Success(customer));
        context.Services.AddSingleton<IControlPlaneCustomerService>(service);
        var dialog = DeferredDialogService.Create();
        context.Services.AddSingleton<IDialogService>(dialog.Service);
        var page = RenderCustomer(context, customer.Id);
        Task first = page.InvokeActionAsync("ArchiveAsync");
        await page.WaitForStateAsync(() => dialog.ShowCount == 1);
        Task duplicate = page.InvokeActionAsync("ArchiveAsync");
        await Task.Yield();
        await Assert.That(dialog.ShowCount).IsEqualTo(1);
        dialog.Complete(accepted: true);
        await Task.WhenAll(first, duplicate);

        await Assert.That(dialog.ShowCount).IsEqualTo(1);
        await Assert.That(service.ArchiveCalls).IsEqualTo(1);
    }

    [Test]
    public async Task CustomerDetail_StaleMutationCompletionCannotReloadPreviousCustomer()
    {
        using var context = CreateContext();
        var customerA = CustomerWithRelation("Mutating A", ControlPlaneLinkRelations.Update);
        var customerB = Customer("Current B", ControlPlaneHal.EmptyLinks);
        var mutation = Pending<ControlPlaneResult<ControlPlaneCustomer>>();
        var service = new CustomerLifecycleService();
        service.EnqueueSuccessfulLoad(customerA);
        service.EnqueueSuccessfulLoad(customerB);
        service.UpdateResult = mutation.Task;
        context.Services.AddSingleton<IControlPlaneCustomerService>(service);
        var page = RenderCustomer(context, customerA.Id);

        page.FindAll("button").Single(element => element.TextContent.Trim() == "Edit").Click();
        Task save = page.FindAll("button").Single(element => element.TextContent.Trim() == "Save")
            .ClickAsync(new MouseEventArgs());
        await page.WaitForStateAsync(() => service.UpdateCalls == 1);
        page.Render(customerB.Id);
        await page.WaitForStateAsync(() => page.Markup.Contains("Current B", StringComparison.Ordinal));

        mutation.SetResult(ControlPlaneResult.Success(customerA));
        await save;

        await Assert.That(service.GetRequests.Count(id => id == customerA.Id)).IsEqualTo(1);
        await AssertSingleHeadingAsync(page, "Current B");
        await Assert.That(page.Markup).DoesNotContain("Customer updated.");
    }

    [Test]
    public async Task CustomerDetail_DisposeCancelsAndIgnoresPendingLoadCompletion()
    {
        var context = CreateContext();
        var customer = Customer("Disposed customer", ControlPlaneHal.EmptyLinks);
        var customerResult = Pending<ControlPlaneResult<ControlPlaneCustomer>>();
        var summaryResult = Pending<ControlPlaneResult<ControlPlaneCustomerOperationsSummary>>();
        var service = new CustomerLifecycleService();
        service.EnqueueLoad(customerResult.Task);
        service.EnqueueSummary(summaryResult.Task);
        context.Services.AddSingleton<IControlPlaneCustomerService>(service);
        _ = RenderCustomer(context, customer.Id);

        context.Dispose();
        await Assert.That(service.LoadTokens[0].IsCancellationRequested).IsTrue();
        await Assert.That(service.SummaryTokens[0].IsCancellationRequested).IsTrue();

        customerResult.SetResult(ControlPlaneResult.Success(customer));
        summaryResult.SetResult(ControlPlaneResult.Success(CustomerSummary(customer)));
        await Task.Yield();
    }

    private static CustomerPage RenderCustomer(BunitContext context, Guid customerId)
    {
        Type pageType = ControlPlaneClientAssembly.Value.GetTypes()
            .Single(type => type.Name == "ControlPlaneCustomerDetailPage");
        MethodInfo render = typeof(ControlPlanePageRenderingCharacterizationTests)
            .GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
            .Single(method => method.Name == nameof(RenderCustomer)
                && method.IsGenericMethodDefinition);
        return (CustomerPage)render.MakeGenericMethod(pageType).Invoke(null, [context, customerId])!;
    }

    private static CustomerPage RenderCustomer<TPage>(BunitContext context, Guid customerId)
        where TPage : IComponent
    {
        RenderFragment fragment = builder =>
        {
            builder.OpenComponent<TPage>(0);
            builder.AddAttribute(1, "CustomerId", customerId);
            builder.CloseComponent();
        };
        return new CustomerPage<TPage>(context.Render<TPage>(fragment));
    }

    private static async Task AssertSingleHeadingAsync(
        CustomerPage page,
        string text)
    {
        await Assert.That(page.FindAll("h1").Count).IsEqualTo(1);
        await Assert.That(page.Find("h1").TextContent).IsEqualTo(text);
    }

    private static AngleSharp.Dom.IElement ArchiveButton(
        CustomerPage page) =>
        page.FindAll("button").Single(element => element.TextContent.Trim() == "Archive");

    private static ControlPlaneCustomer CustomerWithRelation(string name, string relation)
    {
        var customerId = Guid.CreateVersion7();
        var target = ControlPlanePageHalTargets.Customer(customerId, relation)!;
        return Customer(
            name,
            new Dictionary<string, ControlPlaneHalLink>
            {
                [relation] = new(target.Href, target.Method)
            },
            customerId);
    }

    private static TaskCompletionSource<T> Pending<T>() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private abstract class CustomerPage
    {
        public abstract string Markup { get; }
        public abstract AngleSharp.Dom.IElement Find(string selector);
        public abstract IReadOnlyList<AngleSharp.Dom.IElement> FindAll(string selector);
        public abstract void Render(Guid customerId);
        public abstract Task InvokeActionAsync(string methodName);
        public abstract Task WaitForStateAsync(Func<bool> predicate);
    }

    private sealed class CustomerPage<TPage>(IRenderedComponent<TPage> page) : CustomerPage
        where TPage : IComponent
    {
        public override string Markup => page.Markup;

        public override AngleSharp.Dom.IElement Find(string selector) => page.Find(selector);

        public override IReadOnlyList<AngleSharp.Dom.IElement> FindAll(string selector) =>
            page.FindAll(selector);

        public override void Render(Guid customerId) => page.Render(ParameterView.FromDictionary(
            new Dictionary<string, object?> { ["CustomerId"] = customerId }));

        public override Task InvokeActionAsync(string methodName) => page.InvokeAsync(() =>
            (Task)typeof(TPage).GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(page.Instance, null)!);

        public override Task WaitForStateAsync(Func<bool> predicate) =>
            page.WaitForStateAsync(predicate);
    }

    private sealed class CustomerLifecycleService : IControlPlaneCustomerService
    {
        private readonly Queue<Task<ControlPlaneResult<ControlPlaneCustomer>>> _loads = [];
        private readonly Queue<Task<ControlPlaneResult<ControlPlaneCustomerOperationsSummary>>> _summaries = [];

        public List<Guid> GetRequests { get; } = [];
        public List<CancellationToken> LoadTokens { get; } = [];
        public List<CancellationToken> SummaryTokens { get; } = [];
        public int ArchiveCalls { get; private set; }
        public int UpdateCalls { get; private set; }
        public Task<ControlPlaneResult<ControlPlaneCustomer>>? ArchiveResult { get; set; }
        public Task<ControlPlaneResult<ControlPlaneCustomer>>? UpdateResult { get; set; }

        public void EnqueueLoad(Task<ControlPlaneResult<ControlPlaneCustomer>> task) => _loads.Enqueue(task);

        public void EnqueueLoad(ControlPlaneResult<ControlPlaneCustomer> result) =>
            EnqueueLoad(Task.FromResult(result));

        public void EnqueueSummary(Task<ControlPlaneResult<ControlPlaneCustomerOperationsSummary>> task) =>
            _summaries.Enqueue(task);

        public void EnqueueSummary(ControlPlaneResult<ControlPlaneCustomerOperationsSummary> result) =>
            EnqueueSummary(Task.FromResult(result));

        public void EnqueueSuccessfulLoad(ControlPlaneCustomer customer)
        {
            EnqueueLoad(ControlPlaneResult.Success(customer));
            EnqueueSummary(ControlPlaneResult.Success(CustomerSummary(customer)));
        }

        public Task<ControlPlaneResult<ControlPlaneCustomer>> GetAsync(
            Guid customerId,
            CancellationToken cancellationToken = default)
        {
            GetRequests.Add(customerId);
            LoadTokens.Add(cancellationToken);
            return _loads.Dequeue();
        }

        public Task<ControlPlaneResult<ControlPlaneCustomerOperationsSummary>> GetOperationsSummaryAsync(
            Guid customerId,
            CancellationToken cancellationToken = default)
        {
            SummaryTokens.Add(cancellationToken);
            return _summaries.Dequeue();
        }

        public Task<ControlPlaneResult<ControlPlaneCustomer>> UpdateAsync(
            Guid customerId,
            ControlPlaneCustomerUpdateRequest request,
            CancellationToken cancellationToken = default)
        {
            UpdateCalls++;
            return UpdateResult ?? throw new InvalidOperationException("No update result was configured.");
        }

        public Task<ControlPlaneResult<ControlPlaneCustomer>> ArchiveAsync(
            Guid customerId,
            long expectedRevision,
            CancellationToken cancellationToken = default)
        {
            ArchiveCalls++;
            return ArchiveResult ?? throw new InvalidOperationException("No archive result was configured.");
        }

        public Task<ControlPlaneResult<ControlPlanePage<ControlPlaneCustomer>>> ListAsync(
            int pageNumber = 1,
            int pageSize = 50,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ControlPlaneResult<ControlPlaneCustomer>> CreateAsync(
            ControlPlaneCustomerCreateRequest request,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ControlPlaneResult<ControlPlaneCustomer>> RestoreAsync(
            Guid customerId,
            long expectedRevision,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class DeferredDialogService
    {
        private readonly TaskCompletionSource<DialogResult?> _result = Pending<DialogResult?>();

        private DeferredDialogService()
        {
            Service = DispatchProxy.Create<IDialogService, DeferredDialogServiceProxy>();
            var reference = DispatchProxy.Create<IDialogReference, DeferredDialogReferenceProxy>();
            ((DeferredDialogReferenceProxy)(object)reference).Result = _result.Task;
            var proxy = (DeferredDialogServiceProxy)(object)Service;
            proxy.Reference = reference;
            proxy.OnShow = () => ShowCount++;
        }

        public IDialogService Service { get; }
        public int ShowCount { get; private set; }

        public static DeferredDialogService Create() => new();

        public void Complete(bool accepted) =>
            _result.SetResult(accepted ? DialogResult.Ok(true) : DialogResult.Cancel());
    }

    private class DeferredDialogServiceProxy : DispatchProxy
    {
        public required IDialogReference Reference { get; set; }
        public required Action OnShow { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(targetMethod);
            if (targetMethod.Name.StartsWith("ShowAsync", StringComparison.Ordinal))
            {
                OnShow();
                return Task.FromResult(Reference);
            }

            throw new InvalidOperationException($"Unexpected dialog service call {targetMethod.Name}.");
        }
    }

    private class DeferredDialogReferenceProxy : DispatchProxy
    {
        public required Task<DialogResult?> Result { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(targetMethod);
            if (targetMethod.Name == "get_Result")
            {
                return Result;
            }

            throw new InvalidOperationException($"Unexpected dialog reference call {targetMethod.Name}.");
        }
    }
}
