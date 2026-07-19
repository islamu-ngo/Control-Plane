// ABOUTME: Guards the Task 15 Coolify MVC conversion and its frozen HTTP metadata inventory.
// ABOUTME: Proves provider credentials stay write-only while thin controllers retain route contracts.

using System.Reflection;
using Asp.Versioning;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.Application.Features.InfrastructureConnections;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.RateLimiting;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class Task15CoolifyMvcConversionTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    private static readonly ActionContract[] ExpectedActions =
    [
        new("CoolifyConnectionController", "Create", "POST", "", "CreateCoolifyConnection", "Creates and validates a Coolify connection", "control-plane-write", "create", [201, 400, 401, 403, 409, 429, 503]),
        new("CoolifyConnectionController", "Validate", "POST", "{connectionId:guid}/validate", "ValidateCoolifyConnection", "Validates a Coolify connection", "control-plane-write", "validate", [200, 404, 409, 429, 503]),
        new("CoolifyConnectionController", "RotateCredential", "POST", "{connectionId:guid}/rotate-credential", "RotateCoolifyCredential", "Validates and rotates a Coolify credential", "control-plane-write", "rotate-credential", [200, 400, 404, 409, 429, 503]),
        new("CoolifyConnectionController", "Disable", "POST", "{connectionId:guid}/disable", "DisableCoolifyConnection", "Disables a Coolify connection", "control-plane-write", "disable", [200, 404, 409]),
        new("CoolifyConnectionController", "Revoke", "POST", "{connectionId:guid}/revoke", "RevokeCoolifyConnection", "Revokes a Coolify connection and deletes its stored credential", "control-plane-write", "revoke", [200, 404]),
        new("CoolifyDiscoveryController", "List", "GET", "", "ListInfrastructureConnections", "Lists Coolify connections owned by the active partner", "control-plane-read", null, [200, 400, 401, 403, 404]),
        new("CoolifyDiscoveryController", "Get", "GET", "{connectionId:guid}", "GetCoolifyConnection", "Gets a Coolify connection and its current affordances", "control-plane-read", null, [200, 404]),
        new("CoolifyDiscoveryController", "ListProjects", "GET", "{connectionId:guid}/projects", "ListCoolifyProjects", "Lists safe Coolify project summaries", "control-plane-read", null, [200, 401, 403, 404, 409, 429, 503]),
        new("CoolifyDiscoveryController", "ListEnvironments", "GET", "{connectionId:guid}/projects/{projectUuid}/environments", "ListCoolifyEnvironments", "Lists safe Coolify environment summaries for a project", "control-plane-read", null, [200, 400, 401, 403, 404, 409, 429, 503]),
        new("CoolifyDiscoveryController", "ListServices", "GET", "{connectionId:guid}/services", "ListCoolifyServices", "Lists safe Coolify service summaries", "control-plane-read", null, [200, 401, 403, 404, 409, 429, 503]),
        new("CoolifyDiscoveryController", "ListRunningDeployments", "GET", "{connectionId:guid}/running-deployments", "ListCoolifyRunningDeployments", "Lists safe summaries from the Coolify running deployment queue", "control-plane-read", null, [200, 401, 403, 404, 409, 429, 503]),
        new("CoolifyDiscoveryController", "ListServers", "GET", "{connectionId:guid}/servers", "ListCoolifyServers", "Lists safe Coolify server summaries", "control-plane-read", null, [200, 401, 403, 404, 409, 429, 503])
    ];

    [Test]
    public async Task OwnedEndpointModules_AreReplacedByFocusedCoolifyMvcFiles()
    {
        string infrastructure = Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.API/Infrastructure");

        await Assert.That(File.Exists(Path.Combine(
            infrastructure,
            "CoolifyConnectionEndpointExtensions.cs"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(
            infrastructure,
            "CoolifyDiscoveryEndpointExtensions.cs"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(
            infrastructure,
            "CoolifyConnectionController.cs"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(
            infrastructure,
            "CoolifyDiscoveryController.cs"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(
            infrastructure,
            "CreateCoolifyConnectionRequest.cs"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(
            infrastructure,
            "RotateCoolifyCredentialRequest.cs"))).IsTrue();
    }

    [Test]
    public async Task CoolifyControllerActions_PreserveFrozenRoutePolicyAndTransportMetadata()
    {
        Assembly api = typeof(ControlPlaneMutationRelationMetadata).Assembly;
        foreach (IGrouping<string, ActionContract> controllerActions in ExpectedActions.GroupBy(
                     action => action.Controller,
                     StringComparer.Ordinal))
        {
            Type controller = api.GetType(
                $"Event.ControlPlane.API.Infrastructure.{controllerActions.Key}")!;
            await Assert.That(controller).IsNotNull();
            await Assert.That(controller.GetCustomAttribute<ApiControllerAttribute>()).IsNotNull();
            await Assert.That(controller.GetCustomAttribute<ApiVersionNeutralAttribute>()).IsNotNull();
            await Assert.That(controller.GetCustomAttribute<AuthorizeAttribute>()?.Policy)
                .IsEqualTo("control-plane-human-operator");
            await Assert.That(controller.GetCustomAttribute<RouteAttribute>()?.Template)
                .IsEqualTo("api/infrastructure-connections/coolify");
            await Assert.That(controller.GetMethods(BindingFlags.Instance | BindingFlags.Public)
                    .Count(method => method.GetCustomAttributes<HttpMethodAttribute>().Any()))
                .IsEqualTo(controllerActions.Count());

            foreach (ActionContract expected in controllerActions)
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
                    .IsEqualTo(expected.Action is "Create" or "Validate" or "RotateCredential"
                        || expected.Controller == "CoolifyDiscoveryController"
                        && expected.Action is not ("List" or "Get")
                            ? ControlPlaneApiPlatformExtensions.ProviderOperationTimeoutPolicy
                            : expected.Method == HttpMethods.Get
                                ? ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy
                                : ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy);
                await Assert.That(action.GetCustomAttribute<EndpointSummaryAttribute>()?.Summary)
                    .IsEqualTo(expected.Summary);
                await Assert.That(action.GetCustomAttribute<EndpointDescriptionAttribute>()?.Description)
                    .IsEmpty();
                ProducesResponseTypeAttribute[] responses =
                    action.GetCustomAttributes<ProducesResponseTypeAttribute>().ToArray();
                await Assert.That(responses.Select(metadata => metadata.StatusCode).Order())
                    .IsEquivalentTo(expected.ResponseStatuses.Order());
                foreach (ProducesResponseTypeAttribute response in responses)
                {
                    var contentTypes = new MediaTypeCollection();
                    ((IApiResponseMetadataProvider)response).SetContentTypes(contentTypes);
                    string expectedContentType = response.StatusCode is >= 200 and < 300
                        ? "application/json"
                        : "application/problem+json";
                    await Assert.That(contentTypes.ToArray())
                        .IsEquivalentTo([expectedContentType]);
                }

                ControlPlaneMutationRelationMetadata? mutation =
                    action.GetCustomAttribute<ControlPlaneMutationRelationMetadata>();
                await Assert.That(mutation?.Relation).IsEqualTo(expected.MutationRelation);
                await Assert.That(mutation?.Method).IsEqualTo(
                    expected.MutationRelation is null ? null : expected.Method);
            }
        }
    }

    [Test]
    public async Task CoolifyCredentialTransportContracts_RedactSecrets()
    {
        const string canary = "task15-secret-canary";
        var create = new CreateCoolifyConnectionRequest
        {
            Endpoint = new Uri("https://coolify.invalid"),
            TeamReference = "team",
            TokenPermissions = [],
            Credential = canary
        };
        var rotate = new RotateCoolifyCredentialRequest
        {
            TokenPermissions = [],
            Credential = canary
        };

        await Assert.That(create.ToString()).DoesNotContain(canary);
        await Assert.That(rotate.ToString()).DoesNotContain(canary);
        await Assert.That(create.ToString()).Contains("[REDACTED]");
        await Assert.That(rotate.ToString()).Contains("[REDACTED]");
        await Assert.That(typeof(CoolifyConnectionResource).GetProperties()
                .Select(property => property.Name))
            .DoesNotContain("Credential");
    }

    [Test]
    public async Task CollectionCreateHal_UsesTheExactControllerRouteWithoutTrailingSlash()
    {
        var links = (IReadOnlyDictionary<string, ControlPlaneHalLink>)typeof(CoolifyDiscoveryController)
            .GetMethod("CollectionLinks", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, null)!;

        await Assert.That(links[ControlPlaneMutationRelations.Create].Href)
            .IsEqualTo("/api/infrastructure-connections/coolify");
        await Assert.That(links[ControlPlaneMutationRelations.Create].Method)
            .IsEqualTo(HttpMethods.Post);
    }

    [Test]
    public async Task InvalidRotationInput_FailsBeforeCredentialOrProviderAccessWithoutLeakingSecret()
    {
        const string canary = "task15-invalid-rotation-secret-canary";
        var handler = new RotateCoolifyCredentialCommandHandler(
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!);
        var command = new RotateCoolifyCredentialCommand(
            Guid.Parse("01980ae1-0800-7000-8000-000000000002"),
            [],
            canary.AsMemory());
        FluentValidation.ValidationException? failure = null;

        try
        {
            await handler.Handle(command, CancellationToken.None);
        }
        catch (FluentValidation.ValidationException exception)
        {
            failure = exception;
        }

        await Assert.That(failure).IsNotNull();
        await Assert.That(failure!.Errors.Count()).IsEqualTo(1);
        await Assert.That(failure.ToString()).DoesNotContain(canary);
        await Assert.That(command.ToString()).DoesNotContain(canary);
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
        string Controller,
        string Action,
        string Method,
        string Template,
        string Name,
        string Summary,
        string RatePolicy,
        string? MutationRelation,
        IReadOnlyList<int> ResponseStatuses);
}
