// ABOUTME: Guards the Task 16 deployment MVC conversion and its deployment-operation resume contract.
// ABOUTME: Proves deployment mutations retain idempotency, HAL, rate, timeout, and response metadata.

using System.Reflection;
using Asp.Versioning;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.RateLimiting;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class Task16DeploymentMvcConversionTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    private static readonly ActionContract[] ExpectedActions =
    [
        new("List", "GET", "", "ListEventDeployments", "Lists Event deployments owned by the active partner", "", "control-plane-read", null, [200, 400, 401, 403, 404]),
        new("CreatePreview", "POST", "preview", "CreateEventDeploymentPreview", "Creates an Event deployment draft and deterministic preview", "", "control-plane-write", "create-preview", [201, 400, 401, 403, 404, 409, 429, 503]),
        new("UpdatePreview", "POST", "{deploymentId:guid}/preview", "UpdateEventDeploymentPreview", "Creates a new deterministic preview revision for an Event deployment", "", "control-plane-write", "preview", [200, 400, 404, 409, 429, 503]),
        new("ApproveRevision", "POST", "{deploymentId:guid}/revisions/{revision:long}/approve", "ApproveEventDeploymentRevision", "Approves the current unblocked Event deployment preview revision", "", "control-plane-write", "approve", [200, 400, 404, 409, 429]),
        new("ProvisionRevision", "POST", "{deploymentId:guid}/revisions/{revision:long}/provision", "ProvisionEventDeploymentRevision", "Schedules the current exact approved deployment revision", "", "control-plane-write", "provision", [202, 400, 404, 409, 429]),
        new("Get", "GET", "{deploymentId:guid}", "GetEventDeployment", "Gets a partner-owned Event deployment draft", "", "control-plane-read", null, [200, 404, 429]),
        new("GetRevision", "GET", "{deploymentId:guid}/revisions/{revision:long}", "GetEventDeploymentRevision", "Gets an immutable Event deployment preview revision", "", "control-plane-read", null, [200, 404, 429]),
        new("GetLatestRevision", "GET", "{deploymentId:guid}/revisions/latest", "GetLatestEventDeploymentRevision", "Gets the current Event deployment preview revision", "", "control-plane-read", null, [200, 404, 429]),
        new("GetLatestOperation", "GET", "{deploymentId:guid}/operations/latest", "GetLatestEventDeploymentOperation", "Gets the latest direct provisioning operation for an Event deployment", "", "control-plane-read", null, [200, 404, 429])
    ];

    [Test]
    public async Task OwnedEndpointModule_IsReplacedByFocusedDeploymentMvcFiles()
    {
        string deployments = Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.API/Deployments");

        await Assert.That(File.Exists(Path.Combine(
            deployments,
            "EventDeploymentEndpointExtensions.cs"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(
            deployments,
            "EventDeploymentController.cs"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(
            deployments,
            "EventDeploymentRequests.cs"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(
            deployments,
            "EventDeploymentResources.cs"))).IsTrue();
    }

    [Test]
    public async Task DeploymentControllerActions_PreserveFrozenTransportMetadata()
    {
        Assembly api = typeof(ControlPlaneMutationRelationMetadata).Assembly;
        Type controller = api.GetType(
            "Event.ControlPlane.API.Deployments.EventDeploymentController")!;

        await Assert.That(controller).IsNotNull();
        await Assert.That(controller.GetCustomAttribute<ApiControllerAttribute>()).IsNotNull();
        await Assert.That(controller.GetCustomAttribute<ApiVersionNeutralAttribute>()).IsNotNull();
        await Assert.That(controller.GetCustomAttribute<RouteAttribute>()?.Template)
            .IsEqualTo("api/event-deployments");
        await Assert.That(controller.GetCustomAttribute<AuthorizeAttribute>()?.Policy)
            .IsEqualTo("control-plane-human-operator");

        foreach (ActionContract expected in ExpectedActions)
        {
            MethodInfo action = controller.GetMethod(expected.Action)!;
            await Assert.That(action).IsNotNull();
            HttpMethodAttribute http = action.GetCustomAttributes<HttpMethodAttribute>().Single();
            await Assert.That(http.HttpMethods.Single()).IsEqualTo(expected.Method);
            await Assert.That(http.Template).IsEqualTo(expected.Template);
            await Assert.That(http.Name).IsEqualTo(expected.Name);
            await Assert.That(action.GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName)
                .IsEqualTo(expected.RatePolicy);
            await Assert.That(action.GetCustomAttribute<RequestTimeoutAttribute>()?.PolicyName)
                .IsEqualTo(expected.Action is "CreatePreview" or "UpdatePreview"
                    ? ControlPlaneApiPlatformExtensions.ProviderOperationTimeoutPolicy
                    : expected.Method == HttpMethods.Get
                        ? ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy
                        : ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy);
            await Assert.That(action.GetCustomAttribute<EndpointSummaryAttribute>()?.Summary)
                .IsEqualTo(expected.Summary);
            await Assert.That(action.GetCustomAttribute<EndpointDescriptionAttribute>()?.Description)
                .IsEqualTo(expected.Description);
            await Assert.That(action.GetCustomAttributes<ProducesResponseTypeAttribute>()
                    .Select(ResponseContract)
                    .Order())
                .IsEquivalentTo(ExpectedResponseContracts(expected));

            ControlPlaneMutationRelationMetadata? mutation =
                action.GetCustomAttribute<ControlPlaneMutationRelationMetadata>();
            await Assert.That(mutation?.Relation).IsEqualTo(expected.MutationRelation);
            await Assert.That(mutation?.Method).IsEqualTo(
                expected.MutationRelation is null ? null : expected.Method);
        }
    }

    [Test]
    public async Task ProvisionRevision_BindsRequiredIdempotencyHeaderAndAdvertisesConflict()
    {
        Type controller = typeof(ControlPlaneMutationRelationMetadata).Assembly.GetType(
            "Event.ControlPlane.API.Deployments.EventDeploymentController")!;
        MethodInfo provision = controller.GetMethod("ProvisionRevision")!;
        ParameterInfo idempotencyKey = provision.GetParameters()
            .Single(parameter => parameter.Name == "idempotencyKey");

        await Assert.That(idempotencyKey.GetCustomAttribute<FromHeaderAttribute>()?.Name)
            .IsEqualTo("Idempotency-Key");
        await Assert.That(idempotencyKey.GetCustomAttribute<BindRequiredAttribute>()).IsNotNull();
        await Assert.That(provision.GetCustomAttributes<ProducesResponseTypeAttribute>()
                .Select(metadata => metadata.StatusCode))
            .Contains(StatusCodes.Status409Conflict);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null
               && !File.Exists(Path.Combine(directory.FullName, "Event.ControlPlane.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new DirectoryNotFoundException("Could not locate Event.ControlPlane.slnx.");
    }

    private static string ResponseContract(ProducesResponseTypeAttribute metadata)
    {
        var contentTypes = new MediaTypeCollection();
        ((IApiResponseMetadataProvider)metadata).SetContentTypes(contentTypes);
        return $"{metadata.StatusCode}:{string.Join(',', contentTypes.Order(StringComparer.Ordinal))}";
    }

    private static string[] ExpectedResponseContracts(ActionContract expected) =>
        expected.ResponseStatuses
            .Select((statusCode, index) =>
                $"{statusCode}:{(index == 0 ? "application/json" : "application/problem+json")}")
            .Order(StringComparer.Ordinal)
            .ToArray();

    private sealed record ActionContract(
        string Action,
        string Method,
        string Template,
        string Name,
        string Summary,
        string Description,
        string RatePolicy,
        string? MutationRelation,
        IReadOnlyList<int> ResponseStatuses);
}
