// ABOUTME: Exercises every HAL-owned action through its real routable Blazor page and service seam.
// ABOUTME: Rejects absent, stale, and busy dispatches while preserving each terminal result kind.

using System.Reflection;
using Bunit;
using Event.ControlPlane.Blazor;
using Event.ControlPlane.Client;
using Event.ControlPlane.Client.Contracts;
using Event.ControlPlane.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;

namespace Event.ControlPlane.Migration.CharacterizationTests;

public sealed partial class ControlPlanePageRenderingCharacterizationTests
{
    private static readonly PageRelationState[] MatrixStates =
    [
        PageRelationState.Absent,
        PageRelationState.Stale,
        PageRelationState.Busy,
        PageRelationState.Success,
        PageRelationState.Conflict,
        PageRelationState.Failure
    ];

    [Test]
    public async Task EveryOwnedHalRelation_UsesItsProductionPageAndServiceAcrossEveryState()
    {
        var cases = ControlPlaneHalRelationLedgerTests.CurrentBaseline
            .Select(ProductionCase)
            .ToArray();

        await Assert.That(cases.Length).IsEqualTo(32);
        await Assert.That(cases.Select(item => item.Pair).Distinct(StringComparer.Ordinal).Count())
            .IsEqualTo(32);
        await Assert.That(cases.Length * MatrixStates.Length).IsEqualTo(192);
        await Assert.That(cases.Count(item =>
            item.ActionMethod.StartsWith("Dispatch", StringComparison.Ordinal)
            || item.ActionMethod == "MutateAsync"))
            .IsEqualTo(0);

        foreach (var scenario in cases)
        {
            foreach (var state in MatrixStates)
            {
                await using var context = CreateContext();
                MatrixServices services = RegisterMatrixServices(context);
                await RenderAndInvokeAsync(context, services, scenario, state);
            }
        }
    }

    private static async Task RenderAndInvokeAsync(
        BunitContext context,
        MatrixServices services,
        PageRelationCase scenario,
        PageRelationState state)
    {
        Type pageType = ControlPlaneClientAssembly.Value.GetTypes()
            .Single(type => type.Name == scenario.PageName);
        MethodInfo method = typeof(ControlPlanePageRenderingCharacterizationTests)
            .GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
            .Single(candidate => candidate.Name == nameof(RenderAndInvokeAsync)
                && candidate.IsGenericMethodDefinition
                && candidate.GetParameters().Length == 4)
            .MakeGenericMethod(pageType);
        await (Task)method.Invoke(null, [context, services, scenario, state])!;
    }

    private static async Task RenderAndInvokeAsync<TPage>(
        BunitContext context,
        MatrixServices services,
        PageRelationCase scenario,
        PageRelationState state)
        where TPage : IComponent
    {
        context.Render<MudPopoverProvider>();
        IRenderedComponent<TPage> page = context.Render<TPage>();
        ControlPlaneHalTarget target = ControlPlaneHalRelationLedgerTests.ResolveProductionTarget(
            scenario.LedgerScenario)!;
        IControlPlaneHalResource resource = Resource(scenario, target, state);
        MatrixService service = services[scenario.ServiceType];
        MethodInfo serviceMethod = scenario.ServiceType.GetMethods()
            .Single(method => method.Name == scenario.ServiceMethod);
        Type resultType = serviceMethod.ReturnType.GetGenericArguments().Single();
        Type valueType = resultType.GetGenericArguments().Single();
        ControlPlaneResultKind expectedKind = state switch
        {
            PageRelationState.Success => ControlPlaneResultKind.Success,
            PageRelationState.Conflict => ControlPlaneResultKind.Conflict,
            _ => ControlPlaneResultKind.Failed
        };
        object configuredResult = Activator.CreateInstance(
            resultType,
            expectedKind,
            expectedKind == ControlPlaneResultKind.Success
                ? SuccessValue(valueType)
                : null,
            expectedKind == ControlPlaneResultKind.Success
                ? null
                : new ControlPlaneProblem("matrix_outcome", $"{state} outcome."))!;
        service.SetResult(scenario.ServiceMethod, configuredResult);
        int callsBefore = service.Calls(scenario.ServiceMethod);

        await page.InvokeAsync(() => InvokePageActionAsync(
            page.Instance!,
            scenario,
            resource,
            state,
            services));

        bool dispatched = state is PageRelationState.Success
            or PageRelationState.Conflict
            or PageRelationState.Failure;
        await Assert.That(service.Calls(scenario.ServiceMethod) - callsBefore)
            .IsEqualTo(dispatched ? 1 : 0);
        if (dispatched)
        {
            AssertProductionArguments(scenario, resource, service.LastArguments(scenario.ServiceMethod));
            AssertTerminalOutcome(page.Instance!, scenario, expectedKind);
        }
    }

    private static async Task InvokePageActionAsync(
        object page,
        PageRelationCase scenario,
        IControlPlaneHalResource resource,
        PageRelationState state,
        MatrixServices services)
    {
        bool busy = state == PageRelationState.Busy;
        object?[] arguments = [];
        switch (scenario.PageName)
        {
            case "ControlPlaneConnectionsPage":
                arguments = PrepareConnectionAction(page, scenario, resource, services);
                SetField(page, "_busy", busy);
                break;
            case "ControlPlaneCustomerDetailPage":
                var customer = (ControlPlaneCustomer)resource;
                page.GetType().GetProperty("CustomerId")!.SetValue(page, customer.Id);
                SetField(page, "_customer", ControlPlaneResult.Success(customer));
                SetField(page, "_displayName", customer.DisplayName);
                SetField(page, "_mutating", busy);
                break;
            case "ControlPlaneCustomersPage":
                SetField(page, "_result", ControlPlaneResult.Success(
                    (ControlPlanePage<ControlPlaneCustomer>)resource));
                SetField(page, "_displayName", "Matrix customer");
                SetField(page, "_creating", busy);
                break;
            case "ControlPlaneDeploymentsPage":
                arguments = PrepareDeploymentAction(page, scenario, resource, services);
                SetField(page, "_isBusy", busy);
                break;
            case "ControlPlaneFleetPage":
                SetField(page, "_partnerContext", ControlPlaneResult.Success(
                    (ControlPlanePartnerContext)resource));
                SetField(page, "_partnerDisplayName", "Matrix partner");
                SetField(page, "_submitting", busy);
                break;
            case "ControlPlaneOverviewPage":
                arguments = PrepareOverviewAction(page, scenario, resource, state, services);
                SetField(page, "_actionPending", busy);
                break;
            case "ControlPlaneWebhookPublicationsPage":
                var publication = (ControlPlaneWebhookPublication)resource;
                SetField(page, "_publications", ControlPlaneResult.Success(
                    new ControlPlanePage<ControlPlaneWebhookPublication>(
                        [publication], 1, 25, 1, 1, ControlPlaneHal.EmptyLinks)));
                SetField(page, "_selection", ControlPlaneResult.Success(publication));
                SetField(page, "_resolutionReason", "Matrix resolution");
                SetField(page, "_commandBusy", busy);
                break;
            default:
                throw new InvalidOperationException($"{scenario.PageName} does not own a matrix action.");
        }

        MethodInfo action = page.GetType().GetMethod(
            scenario.ActionMethod,
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        await (Task)action.Invoke(page, arguments)!;
    }

    private static object?[] PrepareConnectionAction(
        object page,
        PageRelationCase scenario,
        IControlPlaneHalResource resource,
        MatrixServices services)
    {
        if (resource is ControlPlanePage<ControlPlaneCoolifyConnection> collection)
        {
            SetField(page, "_connections", ControlPlaneResult.Success(collection));
            SetField(page, "_endpoint", "https://coolify.invalid");
            SetField(page, "_teamReference", "matrix-team");
            SetField(page, "_credential", "matrix-credential");
            return [];
        }

        var connection = (ControlPlaneCoolifyConnection)resource;
        SetField(page, "_connections", ControlPlaneResult.Success(
            new ControlPlanePage<ControlPlaneCoolifyConnection>(
                [connection], 1, 50, 1, 1, ControlPlaneHal.EmptyLinks)));
        services[typeof(IControlPlaneInfrastructureService)].SetResult(
            nameof(IControlPlaneInfrastructureService.GetAsync),
            ControlPlaneResult.Success(connection));

        return scenario.Relation switch
        {
            ControlPlaneLinkRelations.Validate or ControlPlaneLinkRelations.Disable =>
                [connection, scenario.Relation],
            ControlPlaneLinkRelations.Revoke => [connection],
            ControlPlaneLinkRelations.RotateCredential => PrepareRotation(page, connection),
            ControlPlaneLinkRelations.ProjectEnvironments => PrepareEnvironmentLookup(page, connection),
            _ => [connection]
        };
    }

    private static object?[] PrepareRotation(object page, ControlPlaneCoolifyConnection connection)
    {
        SetField(page, "_rotationConnectionId", (Guid?)connection.Id);
        SetField(page, "_rotationCredential", "matrix-rotation-credential");
        return [connection];
    }

    private static object?[] PrepareEnvironmentLookup(
        object page,
        ControlPlaneCoolifyConnection connection)
    {
        SetField(page, "_selectedConnection", connection);
        SetField(page, "_selectedProjectUuid", "matrix-project");
        return [];
    }

    private static object?[] PrepareDeploymentAction(
        object page,
        PageRelationCase scenario,
        IControlPlaneHalResource resource,
        MatrixServices services)
    {
        var deployment = resource as ControlPlaneDeployment
            ?? Deployment(DeploymentId, "Matrix deployment", ControlPlaneHal.EmptyLinks);
        SetField(page, "_deploymentsResult", ControlPlaneResult.Success(
            new ControlPlanePage<ControlPlaneDeployment>(
                [deployment], 1, 50, 1, 1,
                resource is ControlPlanePage<ControlPlaneDeployment> collection
                    ? collection.Links
                    : ControlPlaneHal.EmptyLinks)));

        if (resource is ControlPlanePage<ControlPlaneDeployment>)
        {
            SetField(page, "_customerAccountId", deployment.CustomerAccountId);
            SetField(page, "_infrastructureConnectionId", deployment.InfrastructureConnectionId);
            SetField(page, "_displayName", deployment.DisplayName);
            return [deployment.Specification];
        }

        if (resource is ControlPlaneDeployment selected)
        {
            SetField(page, "_selectedDeploymentResult", ControlPlaneResult.Success(selected));
            services[typeof(IControlPlaneDeploymentService)].SetResult(
                nameof(IControlPlaneDeploymentService.GetAsync),
                ControlPlaneResult.Success(selected));
            return scenario.Relation is ControlPlaneLinkRelations.LatestRevision
                or ControlPlaneLinkRelations.LatestOperation
                ? [selected]
                : [selected.Specification];
        }

        SetField(page, "_selectedDeploymentResult", ControlPlaneResult.Success(deployment));
        if (resource is ControlPlaneDeploymentRevision revision)
        {
            SetField(page, "_revisionResult", ControlPlaneResult.Success(revision));
        }
        else
        {
            SetField(page, "_provisioningOperationResult", ControlPlaneResult.Success(
                (ControlPlaneProvisioningOperation)resource));
        }

        return [];
    }

    private static object?[] PrepareOverviewAction(
        object page,
        PageRelationCase scenario,
        IControlPlaneHalResource resource,
        PageRelationState state,
        MatrixServices services)
    {
        SetField(page, "_selectedInstanceId", InstanceId);
        SetField(page, "_instanceGeneration", 1L);
        if (resource is ControlPlaneManagedEventInstance instance)
        {
            SetField(page, "_instance", ControlPlaneResult.Success(instance));
            services[typeof(IControlPlaneManagedInstanceService)].SetResult(
                nameof(IControlPlaneManagedInstanceService.GetAsync),
                ControlPlaneResult.Success(instance));
            return [];
        }

        var connection = (ControlPlaneCoolifyConnection)resource;
        var providerInstance = Instance(ControlPlaneHal.EmptyLinks, connection.Id);
        SetField(page, "_instance", ControlPlaneResult.Success(providerInstance));
        services[typeof(IControlPlaneInfrastructureService)].SetResult(
            nameof(IControlPlaneInfrastructureService.GetAsync),
            ControlPlaneResult.Success(connection));
        long generation = state == PageRelationState.Busy ? 2L : 1L;
        return [providerInstance, InstanceId, generation];
    }

    private static object? SuccessValue(Type valueType)
    {
        if (valueType == typeof(ControlPlaneCustomer))
        {
            return Customer("Matrix customer", ControlPlaneHal.EmptyLinks, CustomerId);
        }

        if (valueType == typeof(ControlPlaneDeploymentPreview))
        {
            return new ControlPlaneDeploymentPreview(
                Deployment(DeploymentId, "Matrix deployment", ControlPlaneHal.EmptyLinks),
                Revision(DeploymentId, ControlPlaneHal.EmptyLinks));
        }

        if (valueType == typeof(ControlPlaneCoolifyConnection))
        {
            return Connection(ConnectionId, ControlPlaneHal.EmptyLinks);
        }

        if (valueType == typeof(ControlPlanePartner))
        {
            return Partner();
        }

        if (valueType == typeof(ControlPlaneDeploymentRevision))
        {
            return Revision(DeploymentId, ControlPlaneHal.EmptyLinks);
        }

        if (valueType == typeof(ControlPlaneProvisioningOperation))
        {
            return Operation(ControlPlaneHal.EmptyLinks);
        }

        if (valueType == typeof(ControlPlaneWebhookPublication))
        {
            return Publication(ControlPlaneHal.EmptyLinks);
        }

        if (valueType.IsGenericType
            && valueType.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
        {
            return Array.CreateInstance(valueType.GetGenericArguments().Single(), 0);
        }

        return null;
    }

    private static void AssertProductionArguments(
        PageRelationCase scenario,
        IControlPlaneHalResource resource,
        object?[] arguments)
    {
        if (arguments.FirstOrDefault() is ControlPlaneCoolifyConnectionCreateRequest connectionCreate)
        {
            Require(connectionCreate.Endpoint == new Uri("https://coolify.invalid"), scenario);
            Require(connectionCreate.TeamReference == "matrix-team", scenario);
            Require(connectionCreate.Credential == "matrix-credential", scenario);
            return;
        }

        if (arguments.FirstOrDefault() is ControlPlaneCustomerCreateRequest customerCreate)
        {
            Require(customerCreate.DisplayName == "Matrix customer", scenario);
            return;
        }

        if (arguments.FirstOrDefault() is ControlPlaneDeploymentCreatePreviewRequest deploymentCreate)
        {
            Require(deploymentCreate.DisplayName == "Matrix deployment", scenario);
            Require(deploymentCreate.CustomerAccountId != Guid.Empty, scenario);
            Require(deploymentCreate.InfrastructureConnectionId != Guid.Empty, scenario);
            return;
        }

        if (arguments.FirstOrDefault() is ControlPlanePartnerBootstrapRequest bootstrap)
        {
            Require(bootstrap.DisplayName == "Matrix partner", scenario);
            return;
        }

        if (arguments.FirstOrDefault() is ControlPlaneCapacityPolicyUpdateRequest capacity)
        {
            Require(capacity.ExpectedRevision == Partner().Revision, scenario);
            return;
        }

        if (scenario.ServiceType == typeof(IControlPlaneInfrastructureService))
        {
            Require(arguments.Length > 0 && arguments[0] is Guid id && id == ConnectionId, scenario);
            if (scenario.Relation == ControlPlaneLinkRelations.ProjectEnvironments)
            {
                Require(arguments[1] as string == "matrix-project", scenario);
            }
            else if (scenario.Relation == ControlPlaneLinkRelations.RotateCredential)
            {
                Require(arguments[1] is ControlPlaneCoolifyCredentialRotationRequest rotation
                    && rotation.Credential == "matrix-rotation-credential", scenario);
            }

            return;
        }

        if (scenario.ServiceType == typeof(IControlPlaneCustomerService))
        {
            var customer = (ControlPlaneCustomer)resource;
            Require(arguments[0] is Guid id && id == customer.Id, scenario);
            if (scenario.Relation == ControlPlaneLinkRelations.Update)
            {
                Require(arguments[1] is ControlPlaneCustomerUpdateRequest update
                    && update.ExpectedRevision == customer.Revision, scenario);
            }
            else
            {
                Require(arguments[1] is long revision && revision == customer.Revision, scenario);
            }

            return;
        }

        if (scenario.ServiceType == typeof(IControlPlaneDeploymentService))
        {
            Guid expectedId = resource is ControlPlaneProvisioningOperation
                ? OperationId
                : DeploymentId;
            Require(arguments[0] is Guid id && id == expectedId, scenario);
            if (scenario.Relation is ControlPlaneLinkRelations.Approve or ControlPlaneLinkRelations.Provision)
            {
                Require(arguments[1] is long revision && revision == 7, scenario);
                Require(arguments[2] as string == "specification-hash", scenario);
                Require(arguments[3] as string == "preview-hash", scenario);
            }

            return;
        }

        if (scenario.ServiceType == typeof(IControlPlaneManagedInstanceService))
        {
            Require(arguments[0] is Guid id && id == InstanceId, scenario);
            if (scenario.Relation is ControlPlaneLinkRelations.Restart or ControlPlaneLinkRelations.Redeploy)
            {
                Require(arguments[1] is string key && key.Length == 32, scenario);
            }

            return;
        }

        if (scenario.ServiceType == typeof(IControlPlaneWebhookPublicationService))
        {
            Require(arguments[0] is Guid id && id == PublicationId, scenario);
            if (scenario.Relation == ControlPlaneLinkRelations.Resolve)
            {
                Require(arguments[1] as string == "Matrix resolution", scenario);
            }
        }
    }

    private static void AssertTerminalOutcome(
        object page,
        PageRelationCase scenario,
        ControlPlaneResultKind expectedKind)
    {
        if (scenario.PageName == "ControlPlaneWebhookPublicationsPage")
        {
            Require((bool)GetField(page, "_commandFailed")!
                == (expectedKind != ControlPlaneResultKind.Success), scenario);
            return;
        }

        string? resultField = scenario switch
        {
            { PageName: "ControlPlaneConnectionsPage", Relation: ControlPlaneLinkRelations.Projects } => "_projects",
            { PageName: "ControlPlaneConnectionsPage", Relation: ControlPlaneLinkRelations.ProjectEnvironments } => "_environments",
            { PageName: "ControlPlaneConnectionsPage", Relation: ControlPlaneLinkRelations.Services } => "_services",
            { PageName: "ControlPlaneConnectionsPage", Relation: ControlPlaneLinkRelations.RunningDeployments } => "_runningDeployments",
            { PageName: "ControlPlaneConnectionsPage", Relation: ControlPlaneLinkRelations.Servers } => "_servers",
            { PageName: "ControlPlaneDeploymentsPage", Relation: ControlPlaneLinkRelations.LatestRevision } => "_revisionResult",
            { PageName: "ControlPlaneDeploymentsPage", Relation: ControlPlaneLinkRelations.LatestOperation } => "_provisioningOperationResult",
            { PageName: "ControlPlaneDeploymentsPage", Relation: ControlPlaneLinkRelations.Self } => "_provisioningOperationResult",
            { PageName: "ControlPlaneOverviewPage", Relation: ControlPlaneLinkRelations.RunningDeployments } => "_deployments",
            { PageName: "ControlPlaneOverviewPage", Relation: ControlPlaneLinkRelations.Servers } => "_servers",
            _ => null
        };
        if (resultField is not null)
        {
            object result = GetField(page, resultField)!;
            var actualKind = (ControlPlaneResultKind)result.GetType().GetProperty("Kind")!.GetValue(result)!;
            Require(actualKind == expectedKind, scenario);
            return;
        }

        bool operationFailed = (bool)GetField(page, "_operationFailed")!;
        Require(operationFailed == (expectedKind != ControlPlaneResultKind.Success), scenario);
    }

    private static void Require(bool condition, PageRelationCase scenario)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"{scenario.Pair} did not preserve production action wiring.");
        }
    }

    private static object? GetField(object instance, string name) =>
        instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(instance);

    private static void SetField(object instance, string name, object value) =>
        instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(instance, value);

    private static MatrixServices RegisterMatrixServices(BunitContext context)
    {
        var services = new MatrixServices();
        services.Add(context, Fake<IControlPlanePartnerService>(
            (nameof(IControlPlanePartnerService.GetContextAsync), MatrixFailure<ControlPlanePartnerContext>())));
        services.Add(context, Fake<IControlPlaneCustomerService>(
            (nameof(IControlPlaneCustomerService.ListAsync), EmptyPage<ControlPlaneCustomer>()),
            (nameof(IControlPlaneCustomerService.GetAsync), MatrixFailure<ControlPlaneCustomer>()),
            (nameof(IControlPlaneCustomerService.GetOperationsSummaryAsync),
                MatrixFailure<ControlPlaneCustomerOperationsSummary>())));
        services.Add(context, Fake<IControlPlaneFleetOperationsService>(
            (nameof(IControlPlaneFleetOperationsService.GetAsync), MatrixFailure<ControlPlaneFleetOperations>())));
        services.Add(context, Fake<IControlPlaneInfrastructureService>(
            (nameof(IControlPlaneInfrastructureService.ListAsync), EmptyPage<ControlPlaneCoolifyConnection>())));
        services.Add(context, Fake<IControlPlaneDeploymentService>(
            (nameof(IControlPlaneDeploymentService.ListAsync), EmptyPage<ControlPlaneDeployment>())));
        services.Add(context, Fake<IControlPlaneManagedInstanceService>(
            (nameof(IControlPlaneManagedInstanceService.ListAsync),
                EmptyPage<ControlPlaneManagedEventInstanceSummary>())));
        services.Add(context, Fake<IControlPlaneWebhookPublicationService>(
            (nameof(IControlPlaneWebhookPublicationService.ListAsync),
                EmptyPage<ControlPlaneWebhookPublication>())));
        context.Services.AddSingleton<IDialogService>(AcceptedDialogService());
        return services;
    }

    private static IDialogService AcceptedDialogService()
    {
        var service = DispatchProxy.Create<IDialogService, AcceptedDialogServiceProxy>();
        ((AcceptedDialogServiceProxy)(object)service).Reference = AcceptedDialogReference();
        return service;
    }

    private static IDialogReference AcceptedDialogReference() =>
        DispatchProxy.Create<IDialogReference, AcceptedDialogReferenceProxy>();

    private static ControlPlaneResult<T> MatrixFailure<T>() =>
        ControlPlaneResult.Failure<T>(
            ControlPlaneResultKind.NotFound,
            new ControlPlaneProblem("matrix_initial_state", "No initial resource."));

    private static IControlPlaneHalResource Resource(
        PageRelationCase scenario,
        ControlPlaneHalTarget target,
        PageRelationState state)
    {
        IReadOnlyDictionary<string, ControlPlaneHalLink> links = state == PageRelationState.Absent
            ? ControlPlaneHal.EmptyLinks
            : new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
            {
                [target.Relation] = new(
                    state == PageRelationState.Stale ? $"{target.Href}/stale" : target.Href,
                    target.Method,
                    Templated: target.Templated)
            };

        return scenario.ResourceKind switch
        {
            PageResourceKind.ConnectionsCollection => new ControlPlanePage<ControlPlaneCoolifyConnection>(
                [], 1, 50, 0, 0, links),
            PageResourceKind.CustomersCollection => new ControlPlanePage<ControlPlaneCustomer>(
                [], 1, 50, 0, 0, links),
            PageResourceKind.DeploymentsCollection => new ControlPlanePage<ControlPlaneDeployment>(
                [], 1, 50, 0, 0, links),
            PageResourceKind.Fleet => new ControlPlanePartnerContext(Partner(), links),
            PageResourceKind.Connection => Connection(ConnectionId, links),
            PageResourceKind.Customer => Customer("Matrix customer", links, CustomerId),
            PageResourceKind.Deployment => Deployment(DeploymentId, "Matrix deployment", links),
            PageResourceKind.Revision => Revision(DeploymentId, links),
            PageResourceKind.Operation => Operation(links),
            PageResourceKind.Instance => Instance(links),
            PageResourceKind.Publication => Publication(links),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario))
        };
    }

    private static PageRelationCase ProductionCase(
        ControlPlaneHalRelationLedgerTests.HalScenario scenario)
    {
        string pageName = scenario.Pair.Split('|')[0].Split('/')[^1];
        if (pageName == "ControlPlaneConnectionsPage")
        {
            return scenario.Relation switch
            {
                ControlPlaneLinkRelations.Create => Case(
                    scenario, pageName, PageResourceKind.ConnectionsCollection,
                    typeof(IControlPlaneInfrastructureService), nameof(IControlPlaneInfrastructureService.CreateAsync),
                    "CreateAsync"),
                ControlPlaneLinkRelations.Validate => ConnectionCase(scenario, pageName, nameof(IControlPlaneInfrastructureService.ValidateAsync)),
                ControlPlaneLinkRelations.RotateCredential => ConnectionCase(scenario, pageName, nameof(IControlPlaneInfrastructureService.RotateCredentialAsync)),
                ControlPlaneLinkRelations.Disable => ConnectionCase(scenario, pageName, nameof(IControlPlaneInfrastructureService.DisableAsync)),
                ControlPlaneLinkRelations.Revoke => ConnectionCase(scenario, pageName, nameof(IControlPlaneInfrastructureService.RevokeAsync)),
                ControlPlaneLinkRelations.Projects => ConnectionCase(scenario, pageName, nameof(IControlPlaneInfrastructureService.ListProjectsAsync)),
                ControlPlaneLinkRelations.ProjectEnvironments => ConnectionCase(scenario, pageName, nameof(IControlPlaneInfrastructureService.ListEnvironmentsAsync)),
                ControlPlaneLinkRelations.Services => ConnectionCase(scenario, pageName, nameof(IControlPlaneInfrastructureService.ListServicesAsync)),
                ControlPlaneLinkRelations.RunningDeployments => ConnectionCase(scenario, pageName, nameof(IControlPlaneInfrastructureService.ListRunningDeploymentsAsync)),
                ControlPlaneLinkRelations.Servers => ConnectionCase(scenario, pageName, nameof(IControlPlaneInfrastructureService.ListServersAsync)),
                _ => throw MissingCase(scenario)
            };
        }

        if (pageName == "ControlPlaneCustomerDetailPage")
        {
            string method = scenario.Relation switch
            {
                ControlPlaneLinkRelations.Update => nameof(IControlPlaneCustomerService.UpdateAsync),
                ControlPlaneLinkRelations.Archive => nameof(IControlPlaneCustomerService.ArchiveAsync),
                ControlPlaneLinkRelations.Restore => nameof(IControlPlaneCustomerService.RestoreAsync),
                _ => throw MissingCase(scenario)
            };
            return Case(
                scenario, pageName, PageResourceKind.Customer,
                typeof(IControlPlaneCustomerService), method,
                scenario.Relation switch
                {
                    ControlPlaneLinkRelations.Update => "UpdateAsync",
                    ControlPlaneLinkRelations.Archive => "ArchiveAsync",
                    ControlPlaneLinkRelations.Restore => "RestoreAsync",
                    _ => throw MissingCase(scenario)
                });
        }

        if (pageName == "ControlPlaneCustomersPage")
        {
            return Case(
                scenario, pageName, PageResourceKind.CustomersCollection,
                typeof(IControlPlaneCustomerService), nameof(IControlPlaneCustomerService.CreateAsync),
                "CreateAsync");
        }

        if (pageName == "ControlPlaneDeploymentsPage")
        {
            return scenario.Relation switch
            {
                ControlPlaneLinkRelations.CreatePreview => Case(
                    scenario, pageName, PageResourceKind.DeploymentsCollection,
                    typeof(IControlPlaneDeploymentService), nameof(IControlPlaneDeploymentService.CreatePreviewAsync),
                    "CreatePreviewAsync"),
                ControlPlaneLinkRelations.LatestRevision => DeploymentCase(
                    scenario, pageName, PageResourceKind.Deployment,
                    nameof(IControlPlaneDeploymentService.GetLatestRevisionAsync), "SelectDeploymentAsync"),
                ControlPlaneLinkRelations.LatestOperation => DeploymentCase(
                    scenario, pageName, PageResourceKind.Deployment,
                    nameof(IControlPlaneDeploymentService.GetLatestOperationAsync), "SelectDeploymentAsync"),
                ControlPlaneLinkRelations.Preview => DeploymentCase(
                    scenario, pageName, PageResourceKind.Deployment,
                    nameof(IControlPlaneDeploymentService.RepreviewAsync), "RepreviewAsync"),
                ControlPlaneLinkRelations.Approve => DeploymentCase(
                    scenario, pageName, PageResourceKind.Revision,
                    nameof(IControlPlaneDeploymentService.ApproveAsync), "ApproveAsync"),
                ControlPlaneLinkRelations.Provision => DeploymentCase(
                    scenario, pageName, PageResourceKind.Revision,
                    nameof(IControlPlaneDeploymentService.ProvisionAsync), "ProvisionAsync"),
                ControlPlaneLinkRelations.Cancel => DeploymentCase(
                    scenario, pageName, PageResourceKind.Operation,
                    nameof(IControlPlaneDeploymentService.CancelOperationAsync), "CancelOperationAsync"),
                ControlPlaneLinkRelations.Self => DeploymentCase(
                    scenario, pageName, PageResourceKind.Operation,
                    nameof(IControlPlaneDeploymentService.GetOperationAsync), "RefreshOperationAsync"),
                _ => throw MissingCase(scenario)
            };
        }

        if (pageName == "ControlPlaneFleetPage")
        {
            string method = scenario.Relation switch
            {
                ControlPlaneLinkRelations.Bootstrap => nameof(IControlPlanePartnerService.BootstrapAsync),
                ControlPlaneLinkRelations.UpdateCapacity => nameof(IControlPlanePartnerService.UpdateCapacityPolicyAsync),
                _ => throw MissingCase(scenario)
            };
            return Case(
                scenario, pageName, PageResourceKind.Fleet,
                typeof(IControlPlanePartnerService), method,
                scenario.Relation == ControlPlaneLinkRelations.Bootstrap
                    ? "BootstrapAsync"
                    : "UpdateCapacityAsync");
        }

        if (pageName == "ControlPlaneOverviewPage")
        {
            if (scenario.Relation is ControlPlaneLinkRelations.RunningDeployments
                or ControlPlaneLinkRelations.Servers)
            {
                string serviceMethodName = scenario.Relation == ControlPlaneLinkRelations.Servers
                    ? nameof(IControlPlaneInfrastructureService.ListServersAsync)
                    : nameof(IControlPlaneInfrastructureService.ListRunningDeploymentsAsync);
                return Case(
                    scenario, pageName, PageResourceKind.Connection,
                    typeof(IControlPlaneInfrastructureService), serviceMethodName,
                    "LoadProviderAsync");
            }

            string method = scenario.Relation switch
            {
                ControlPlaneLinkRelations.IssueRegistrationChallenge => nameof(IControlPlaneManagedInstanceService.IssueRegistrationChallengeAsync),
                ControlPlaneLinkRelations.RefreshStatus => nameof(IControlPlaneManagedInstanceService.RefreshStatusAsync),
                ControlPlaneLinkRelations.Restart => nameof(IControlPlaneManagedInstanceService.RestartAsync),
                ControlPlaneLinkRelations.Redeploy => nameof(IControlPlaneManagedInstanceService.RedeployAsync),
                _ => throw MissingCase(scenario)
            };
            return Case(
                scenario, pageName, PageResourceKind.Instance,
                typeof(IControlPlaneManagedInstanceService), method,
                scenario.Relation switch
                {
                    ControlPlaneLinkRelations.IssueRegistrationChallenge => "IssueRegistrationChallengeAsync",
                    ControlPlaneLinkRelations.RefreshStatus => "RefreshStatusAsync",
                    ControlPlaneLinkRelations.Restart => "RestartAsync",
                    ControlPlaneLinkRelations.Redeploy => "RedeployAsync",
                    _ => throw MissingCase(scenario)
                });
        }

        if (pageName == "ControlPlaneWebhookPublicationsPage")
        {
            string method = scenario.Relation switch
            {
                ControlPlaneLinkRelations.Retry =>
                    nameof(IControlPlaneWebhookPublicationService.RetryAsync),
                ControlPlaneLinkRelations.Resolve =>
                    nameof(IControlPlaneWebhookPublicationService.ResolveAsync),
                _ => throw MissingCase(scenario)
            };
            return Case(
                scenario, pageName, PageResourceKind.Publication,
                typeof(IControlPlaneWebhookPublicationService), method,
                scenario.Relation == ControlPlaneLinkRelations.Retry
                    ? "RetryAsync"
                    : "ResolveAsync");
        }

        throw MissingCase(scenario);
    }

    private static PageRelationCase ConnectionCase(
        ControlPlaneHalRelationLedgerTests.HalScenario scenario,
        string pageName,
        string method) =>
        Case(
            scenario, pageName, PageResourceKind.Connection,
            typeof(IControlPlaneInfrastructureService), method,
            scenario.Relation switch
            {
                ControlPlaneLinkRelations.Validate or ControlPlaneLinkRelations.Disable => "RunLifecycleAsync",
                ControlPlaneLinkRelations.Revoke => "RevokeAsync",
                ControlPlaneLinkRelations.RotateCredential => "RotateCredentialAsync",
                ControlPlaneLinkRelations.Projects => "LoadProjectsAsync",
                ControlPlaneLinkRelations.ProjectEnvironments => "LoadEnvironmentsAsync",
                ControlPlaneLinkRelations.Services => "LoadServicesAsync",
                ControlPlaneLinkRelations.RunningDeployments => "LoadRunningDeploymentsAsync",
                ControlPlaneLinkRelations.Servers => "LoadServersAsync",
                _ => throw MissingCase(scenario)
            });

    private static PageRelationCase DeploymentCase(
        ControlPlaneHalRelationLedgerTests.HalScenario scenario,
        string pageName,
        PageResourceKind resourceKind,
        string method,
        string action) =>
        Case(
            scenario, pageName, resourceKind,
            typeof(IControlPlaneDeploymentService), method, action);

    private static PageRelationCase Case(
        ControlPlaneHalRelationLedgerTests.HalScenario scenario,
        string pageName,
        PageResourceKind resourceKind,
        Type serviceType,
        string serviceMethod,
        string actionMethod) =>
        new(
            scenario.Pair,
            pageName,
            scenario.Relation,
            resourceKind,
            serviceType,
            serviceMethod,
            actionMethod,
            scenario);

    private static InvalidOperationException MissingCase(
        ControlPlaneHalRelationLedgerTests.HalScenario scenario) =>
        new($"No production component case owns {scenario.Pair}.");

    private static ControlPlanePartner Partner() =>
        new(
            Guid.Parse("01980b25-6400-7000-8000-000000000506"),
            "Matrix partner",
            ControlPlaneAccountStatus.Active,
            1,
            new ControlPlaneCapacityPolicy(1, 1, 1, 1, 1, 1),
            MatrixNow,
            MatrixNow);

    private static ControlPlaneProvisioningOperation Operation(
        IReadOnlyDictionary<string, ControlPlaneHalLink> links) =>
        new(
            OperationId,
            DeploymentId,
            null,
            ControlPlaneProvisioningOperationKind.Provision,
            ControlPlaneProvisioningOperationStatus.Pending,
            1,
            7,
            "specification-hash",
            null,
            null,
            "Queued",
            ControlPlaneOperationReconciliationStatus.Pending,
            null,
            null,
            null,
            MatrixNow,
            MatrixNow,
            null,
            [],
            links);

    private static ControlPlaneManagedEventInstance Instance(
        IReadOnlyDictionary<string, ControlPlaneHalLink> links,
        Guid? connectionId = null) =>
        new(
            InstanceId,
            CustomerId,
            DeploymentId,
            "Matrix instance",
            ControlPlaneEventDeploymentMode.SingleTenant,
            ControlPlaneManagedEventEnvironment.Production,
            ControlPlaneManagedEventInstanceOrigin.Provisioned,
            new Uri("https://event.invalid"),
            null,
            null,
            "1.0.0",
            "1.0",
            ControlPlaneInstanceRegistrationState.Registered,
            ControlPlaneInstanceTrustState.Trusted,
            ControlPlaneInstanceCompatibilityState.Compatible,
            connectionId is { } providerConnectionId
                ?
                [
                    new ControlPlaneProviderResourceBinding(
                        Guid.Parse("01980b25-6400-7000-8000-000000000507"),
                        providerConnectionId,
                        ControlPlaneProviderResourceKind.Server,
                        ControlPlaneProviderResourceRole.Runtime,
                        "matrix-server",
                        ControlPlaneProviderResourceOwnership.PreExisting,
                        MatrixNow,
                        MatrixNow)
                ]
                : [],
            null,
            [],
            [],
            [],
            [],
            MatrixNow,
            MatrixNow,
            links);

    private static ControlPlaneWebhookPublication Publication(
        IReadOnlyDictionary<string, ControlPlaneHalLink> links) =>
        new(
            PublicationId,
            Guid.Parse("01980b25-6400-7000-8000-000000000508"),
            CustomerId,
            "customer",
            CustomerId,
            "deployment.failed",
            1,
            "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
            128,
            ControlPlaneWebhookPublicationStatus.DeadLettered,
            8,
            MatrixNow.AddHours(-2),
            MatrixNow.AddHours(-2),
            MatrixNow.AddHours(-1),
            null,
            "provider-unavailable",
            null,
            MatrixNow.AddHours(-1),
            null,
            null,
            null,
            null,
            links);

    private static readonly Guid ConnectionId = Guid.Parse("01980b25-6400-7000-8000-000000000501");
    private static readonly Guid CustomerId = Guid.Parse("01980b25-6400-7000-8000-000000000502");
    private static readonly Guid DeploymentId = Guid.Parse("01980b25-6400-7000-8000-000000000503");
    private static readonly Guid OperationId = Guid.Parse("01980b25-6400-7000-8000-000000000504");
    private static readonly Guid InstanceId = Guid.Parse("01980b25-6400-7000-8000-000000000505");
    private static readonly Guid PublicationId = Guid.Parse("01980b25-6400-7000-8000-000000000506");
    private static readonly DateTimeOffset MatrixNow = new(2026, 7, 19, 12, 0, 0, TimeSpan.Zero);

    private sealed record PageRelationCase(
        string Pair,
        string PageName,
        string Relation,
        PageResourceKind ResourceKind,
        Type ServiceType,
        string ServiceMethod,
        string ActionMethod,
        ControlPlaneHalRelationLedgerTests.HalScenario LedgerScenario);

    private sealed class MatrixServices
    {
        private readonly Dictionary<Type, MatrixService> _services = [];

        public MatrixService this[Type type] => _services[type];

        public void Add<T>(BunitContext context, T service) where T : class
        {
            context.Services.AddSingleton(service);
            var proxy = (FocusedServiceProxy<T>)(object)service;
            _services[typeof(T)] = new(
                (method, result) =>
                {
                    var results = proxy.Results.ToDictionary(StringComparer.Ordinal);
                    results[method] = result;
                    proxy.Results = results;
                },
                method => proxy.Calls.GetValueOrDefault(method),
                method => proxy.LastArguments[method]);
        }
    }

    private sealed record MatrixService(
        Action<string, object> SetResult,
        Func<string, int> Calls,
        Func<string, object?[]> LastArguments);

    private class AcceptedDialogServiceProxy : DispatchProxy
    {
        public required IDialogReference Reference { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(targetMethod);
            if (targetMethod.Name.StartsWith("ShowAsync", StringComparison.Ordinal))
            {
                return Task.FromResult(Reference);
            }

            throw new InvalidOperationException($"Unexpected dialog service call {targetMethod.Name}.");
        }
    }

    private class AcceptedDialogReferenceProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(targetMethod);
            if (targetMethod.Name == "get_Result")
            {
                return Task.FromResult<DialogResult?>(DialogResult.Ok(true));
            }

            throw new InvalidOperationException($"Unexpected dialog reference call {targetMethod.Name}.");
        }
    }

    private enum PageResourceKind
    {
        ConnectionsCollection,
        CustomersCollection,
        DeploymentsCollection,
        Fleet,
        Connection,
        Customer,
        Deployment,
        Revision,
        Operation,
        Instance,
        Publication
    }

    private enum PageRelationState
    {
        Absent,
        Stale,
        Busy,
        Success,
        Conflict,
        Failure
    }

}
