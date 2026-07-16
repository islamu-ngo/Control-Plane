// ABOUTME: Guards the Task 16 deployment MVC conversion and its frozen eight-operation contract.
// ABOUTME: Proves deployment mutations retain idempotency, HAL, rate, timeout, and response metadata.

using System.Reflection;
using Asp.Versioning;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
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
        new("GetLatestRevision", "GET", "{deploymentId:guid}/revisions/latest", "GetLatestEventDeploymentRevision", "Gets the current Event deployment preview revision", "", "control-plane-read", null, [200, 404, 429])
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
                .IsEqualTo(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);
            await Assert.That(action.GetCustomAttribute<EndpointSummaryAttribute>()?.Summary)
                .IsEqualTo(expected.Summary);
            await Assert.That(action.GetCustomAttribute<EndpointDescriptionAttribute>()?.Description)
                .IsEqualTo(expected.Description);
            await Assert.That(action.GetCustomAttributes<ProducesResponseTypeAttribute>()
                    .Select(metadata => metadata.StatusCode)
                    .Order())
                .IsEquivalentTo(expected.ResponseStatuses.Order());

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
