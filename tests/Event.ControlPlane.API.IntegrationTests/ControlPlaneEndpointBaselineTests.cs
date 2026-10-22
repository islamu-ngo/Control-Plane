// ABOUTME: Freezes the API business route snapshot, OpenAPI contract, and runtime transport metadata.
// ABOUTME: Keeps Partner bootstrap visibility, NDJSON evidence export, and HAL mutation metadata on a tight baseline.

using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.OpenApi;
using Event.ControlPlane.API.Partners;
using Event.ControlPlane.API.Platform;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class ControlPlaneEndpointBaselineTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();
    private const string HumanOperatorAuthorization =
        "anonymous=False|registration=False|auth=schemes=-,policy=control-plane-human-operator,roles=-";

    private static readonly IReadOnlyDictionary<string, string> SpecialAuthorizationContracts =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["POST /api/client-onboarding"] = Policy("control-plane-partner-onboarding-create"),
            ["POST /api/client-onboarding/preview"] = Policy("control-plane-partner-onboarding-create"),
            ["GET /api/client-onboarding/{onboardingOrderId}"] = Policy("control-plane-partner-onboarding-read"),
            ["POST /api/client-onboarding/{onboardingOrderId}/approve"] = Policy("control-plane-partner-onboarding-create"),
            ["POST /api/client-onboarding/{onboardingOrderId}/cancel"] = Policy("control-plane-partner-onboarding-cancel"),
            ["GET /api/client-onboarding/{onboardingOrderId}/events"] = Policy("control-plane-partner-onboarding-read"),
            ["POST /api/client-onboarding/{onboardingOrderId}/execute"] = Policy("control-plane-partner-onboarding-create"),
            ["GET /api/client-onboarding/{onboardingOrderId}/operation"] = Policy("control-plane-partner-onboarding-read"),
            ["POST /api/client-onboarding/{onboardingOrderId}/retry"] = Policy("control-plane-partner-onboarding-create"),
            ["GET /api/initialization"] = Policy("control-plane-human-bootstrap"),
            ["POST /api/initialization/owner"] = Policy("control-plane-human-bootstrap"),
            ["POST /api/initialization/proof"] = Policy("control-plane-human-bootstrap"),
            ["POST /api/initialization/secret"] = Policy("control-plane-human-bootstrap"),
            ["POST /api/managed-event-instances/{managedEventInstanceId}/registration"] =
                "anonymous=True|registration=True|auth=",
            ["GET /api/managed-tenant-bindings/{bindingId}"] = Policy("control-plane-partner-onboarding-read"),
            ["GET /api/operators/me"] = Policy("control-plane-human-enrollment"),
            ["POST /api/partner-customers"] = Policy("control-plane-partner-customers-create"),
            ["POST /api/webhooks/portal-access"] = Policy("control-plane-partner-onboarding-create")
        };

    private static readonly IReadOnlyDictionary<string, string> ExpectedMutationRelations =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["POST /api/client-onboarding"] = "create:POST",
            ["POST /api/client-onboarding/preview"] = "preview:POST",
            ["POST /api/client-onboarding/{onboardingOrderId}/approve"] = "approve:POST",
            ["POST /api/client-onboarding/{onboardingOrderId}/cancel"] = "cancel:POST",
            ["POST /api/client-onboarding/{onboardingOrderId}/execute"] = "execute:POST",
            ["POST /api/client-onboarding/{onboardingOrderId}/retry"] = "retry:POST",
            ["POST /api/customers"] = "create:POST",
            ["PUT /api/customers/{customerAccountId}"] = "update:PUT",
            ["POST /api/customers/{customerAccountId}/archive"] = "archive:POST",
            ["POST /api/customers/{customerAccountId}/provisioning-profiles"] = "create:POST",
            ["POST /api/customers/{customerAccountId}/provisioning-profiles/{revision}/approve"] = "approve:POST",
            ["POST /api/customers/{customerAccountId}/provisioning-profiles/{sourceRevision}/clone"] = "clone:POST",
            ["POST /api/customers/{customerAccountId}/restore"] = "restore:POST",
            ["POST /api/event-deployments/preview"] = "create-preview:POST",
            ["POST /api/event-deployments/{deploymentId}/preview"] = "preview:POST",
            ["POST /api/event-deployments/{deploymentId}/revisions/{revision}/approve"] = "approve:POST",
            ["POST /api/event-deployments/{deploymentId}/revisions/{revision}/provision"] = "provision:POST",
            ["POST /api/infrastructure-connections/coolify"] = "create:POST",
            ["POST /api/infrastructure-connections/coolify/{connectionId}/disable"] = "disable:POST",
            ["POST /api/infrastructure-connections/coolify/{connectionId}/revoke"] = "revoke:POST",
            ["POST /api/infrastructure-connections/coolify/{connectionId}/rotate-credential"] = "rotate-credential:POST",
            ["POST /api/infrastructure-connections/coolify/{connectionId}/validate"] = "validate:POST",
            ["POST /api/initialization/owner"] = "claim-first-owner:POST",
            ["POST /api/initialization/proof"] = "issue-bootstrap-proof:POST",
            ["POST /api/initialization/secret"] = "rotate-bootstrap-secret:POST",
            ["POST /api/managed-event-instances/adopt"] = "adopt:POST",
            ["POST /api/managed-event-instances/{managedEventInstanceId}/provider-bindings/coolify"] = "bind-provider-resources:POST",
            ["POST /api/managed-event-instances/{managedEventInstanceId}/provider:reconcile"] = "reconcile-provider:POST",
            ["POST /api/managed-event-instances/{managedEventInstanceId}/redeploy"] = "redeploy:POST",
            ["POST /api/managed-event-instances/{managedEventInstanceId}/registration"] = "complete-registration:POST",
            ["POST /api/managed-event-instances/{managedEventInstanceId}/registration-challenges"] = "issue-registration-challenge:POST",
            ["POST /api/managed-event-instances/{managedEventInstanceId}/restart"] = "restart:POST",
            ["POST /api/managed-event-instances/{managedEventInstanceId}/status:refresh"] = "refresh-status:POST",
            ["POST /api/operations/{operationId}/cancel"] = "cancel:POST",
            ["POST /api/operators/{operatorAccountId}/activate"] = "activate:POST",
            ["POST /api/operators/{operatorAccountId}/disable"] = "disable:POST",
            ["POST /api/operators/{operatorAccountId}/enable"] = "enable:POST",
            ["POST /api/operators/{operatorAccountId}/roles/{role}/grant"] = "grant-role:POST",
            ["POST /api/operators/{operatorAccountId}/roles/{role}/revoke"] = "revoke-role:POST",
            ["POST /api/partner-customers"] = "create:POST",
            ["POST /api/partners/bootstrap"] = "bootstrap:POST",
            ["POST /api/partners/capacity-policy"] = "update-capacity-policy:POST",
            ["POST /api/support-grants"] = "create:POST",
            ["POST /api/support-grants/{supportGrantId}/revoke"] = "revoke:POST",
            ["POST /api/webhooks/portal-access"] = "manage-webhooks:POST",
            ["POST /api/webhooks/publications/{publicationId}/resolve"] = "resolve:POST",
            ["POST /api/webhooks/publications/{publicationId}/retry"] = "retry:POST"
        };

    [Test]
    public async Task BusinessRoutes_MatchTheCheckedOpenApiSnapshotAndTransportMetadata()
    {
        await using var app = BuildBusinessApp(Environments.Development, includeDevelopmentBootstrapInOpenApi: false);
        var runtime = BusinessRoutes(app);

        using var openApi = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.API/schemas/openapi.json")));
        var operations = OpenApiOperations(openApi.RootElement);

        await Assert.That(runtime.Keys.Order(StringComparer.Ordinal))
            .IsEquivalentTo(operations.Keys.Order(StringComparer.Ordinal));

        foreach (var (key, endpoint) in runtime)
        {
            await Assert.That(operations.ContainsKey(key)).IsTrue();
            var operation = operations[key];

            await Assert.That(OpenApiOperationId(operation)).IsEqualTo(endpoint.Name);
            await Assert.That(OpenApiSecurityScheme(operation))
                .IsEqualTo(ExpectedSecurityScheme(endpoint.Endpoint));
            await Assert.That(AuthorizationContract(endpoint.Endpoint))
                .IsEqualTo(SpecialAuthorizationContracts.GetValueOrDefault(key, HumanOperatorAuthorization));
            await Assert.That(EnableRatePolicy(endpoint.Endpoint))
                .IsEqualTo(ExpectedRatePolicy(endpoint.Path, endpoint.Method));
            await Assert.That(endpoint.Endpoint.Metadata.GetMetadata<RequestTimeoutAttribute>()?.PolicyName)
                .IsEqualTo(ExpectedTimeoutPolicy(endpoint.Name, endpoint.Method));
            await Assert.That(RuntimeResponseContracts(endpoint.Endpoint))
                .IsEquivalentTo(OpenApiResponseContracts(operation));

            var (successStatusCode, success) = SuccessResponse(operation);
            if (string.Equals(endpoint.Name, "ExportOperationalEvidence", StringComparison.Ordinal))
            {
                await Assert.That(SuccessContentTypes(success))
                    .IsEquivalentTo(new[] { "application/x-ndjson" });
                await Assert.That(success.TryGetProperty("headers", out var headers)).IsTrue();
                await Assert.That(headers.EnumerateObject().Select(property => property.Name))
                    .IsEquivalentTo(new[]
                    {
                        "X-Evidence-Record-Count",
                        "X-Evidence-Byte-Count",
                        "X-Evidence-Truncated",
                        "X-Evidence-Max-Records",
                        "X-Evidence-Max-Bytes"
                    });
            }
            else if (successStatusCode == "204")
            {
                await Assert.That(SuccessContentTypes(success)).IsEmpty();
            }
            else
            {
                await Assert.That(SuccessContentTypes(success)).Contains("application/json");
            }

            foreach (var problem in ProblemResponses(operation))
            {
                await Assert.That(problem.TryGetProperty("content", out var content)).IsTrue();
                await Assert.That(content.EnumerateObject().Select(property => property.Name))
                    .IsEquivalentTo(new[] { "application/problem+json" });
            }

            var mutation = endpoint.Endpoint.Metadata.GetMetadata<ControlPlaneMutationRelationMetadata>();
            if (!ExpectedMutationRelations.TryGetValue(key, out var expectedMutation))
            {
                await Assert.That(mutation).IsNull();
            }
            else
            {
                await Assert.That(mutation).IsNotNull();
                await Assert.That($"{mutation!.Relation}:{mutation.Method}").IsEqualTo(expectedMutation);
            }
        }

        await Assert.That(runtime.Values.Count(endpoint => endpoint.Endpoint.Metadata
                .GetMetadata<ControlPlaneMutationRelationMetadata>() is not null))
            .IsEqualTo(ExpectedMutationRelations.Count);
        await Assert.That(SpecialAuthorizationContracts.Keys.Where(key => !runtime.ContainsKey(key)))
            .IsEmpty();
    }

    [Test]
    public async Task PartnerBootstrap_ChangesOnlyWithDevelopmentOrOpenApiVisibility()
    {
        await using var development = BuildBusinessApp(Environments.Development, includeDevelopmentBootstrapInOpenApi: false);
        await using var production = BuildBusinessApp(Environments.Production, includeDevelopmentBootstrapInOpenApi: false);
        await using var openApiVisibility = BuildBusinessApp(Environments.Production, includeDevelopmentBootstrapInOpenApi: true);

        await Assert.That(BusinessRoutes(development).ContainsKey(Key("/api/partners/bootstrap", HttpMethods.Post)))
            .IsTrue();
        await Assert.That(BusinessRoutes(production).ContainsKey(Key("/api/partners/bootstrap", HttpMethods.Post)))
            .IsFalse();
        await Assert.That(BusinessRoutes(openApiVisibility).ContainsKey(Key("/api/partners/bootstrap", HttpMethods.Post)))
            .IsTrue();
        await Assert.That(BusinessRoutes(development)).Count().IsEqualTo(85);
        await Assert.That(BusinessRoutes(production)).Count().IsEqualTo(84);
        await Assert.That(BusinessRoutes(openApiVisibility)).Count().IsEqualTo(85);

        using var openApi = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.API/schemas/openapi.json")));
        await Assert.That(openApi.RootElement.GetProperty("paths")
                .TryGetProperty("/api/partners/bootstrap", out _))
            .IsTrue();
    }

    private static WebApplication BuildBusinessApp(string environmentName, bool includeDevelopmentBootstrapInOpenApi)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = environmentName
        });
        builder.Services.AddControlPlaneApiPlatform(builder.Configuration);
        builder.Services.AddPartnerBootstrapVisibility(
            builder.Environment.IsDevelopment() || includeDevelopmentBootstrapInOpenApi);
        builder.Services.AddSingleton<ISender>(_ => null!);
        builder.Services.AddControllers()
            .AddApplicationPart(typeof(ControlPlaneApiPlatformExtensions).Assembly);
        var app = builder.Build();
        app.MapControllers();
        return app;
    }

    private static IReadOnlyDictionary<string, JsonElement> OpenApiOperations(JsonElement root)
    {
        var operations = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var path in root.GetProperty("paths").EnumerateObject())
        {
            foreach (var operation in path.Value.EnumerateObject())
            {
                if (!IsHttpMethodName(operation.Name))
                {
                    continue;
                }

                operations.Add(Key(path.Name, operation.Name.ToUpperInvariant()), operation.Value);
            }
        }

        return operations;
    }

    private static string OpenApiOperationId(JsonElement operation) =>
        operation.GetProperty("operationId").GetString() ?? string.Empty;

    private static string OpenApiSecurityScheme(JsonElement operation)
    {
        var security = operation.GetProperty("security").EnumerateArray().Single().EnumerateObject().Single();
        return security.Name;
    }

    private static (string StatusCode, JsonElement Response) SuccessResponse(JsonElement operation)
    {
        var response = operation.GetProperty("responses")
            .EnumerateObject()
            .Single(response => response.Name.StartsWith('2'));
        return (response.Name, response.Value);
    }

    private static JsonElement[] ProblemResponses(JsonElement operation) =>
        operation.GetProperty("responses")
            .EnumerateObject()
            .Where(response => !response.Name.StartsWith('2'))
            .Select(response => response.Value)
            .ToArray();

    private static IReadOnlyList<string> SuccessContentTypes(JsonElement response) =>
        response.TryGetProperty("content", out var content)
            ? content.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToArray()
            : [];

    private static string[] OpenApiResponseContracts(JsonElement operation) =>
        operation.GetProperty("responses")
            .EnumerateObject()
            .Select(response => $"{response.Name}:{string.Join(',', SuccessContentTypes(response.Value))}")
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static string[] RuntimeResponseContracts(RouteEndpoint endpoint)
    {
        var contracts = new List<(int StatusCode, IEnumerable<string> ContentTypes)>();
        if (endpoint.Metadata.GetMetadata<ControllerActionDescriptor>() is { } action)
        {
            contracts.AddRange(action.MethodInfo.GetCustomAttributes<ProducesResponseTypeAttribute>()
                .Select(metadata => (
                    metadata.StatusCode,
                    ContentTypes(metadata).AsEnumerable())));
        }

        contracts.AddRange(endpoint.Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>()
            .Select(metadata => (
                metadata.StatusCode,
                metadata.ContentTypes.AsEnumerable())));
        if (endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>() is not null)
        {
            contracts.Add((StatusCodes.Status429TooManyRequests, ["application/problem+json"]));
        }

        if (endpoint.Metadata.GetMetadata<RequestTimeoutAttribute>() is not null)
        {
            contracts.Add((StatusCodes.Status504GatewayTimeout, ["application/problem+json"]));
        }

        if (endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null
            && endpoint.Metadata.GetMetadata<IAuthorizeData>() is not null
            && endpoint.Metadata.GetMetadata<RegistrationChallengeAuthenticationMetadata>() is null)
        {
            contracts.Add((StatusCodes.Status503ServiceUnavailable, ["application/problem+json"]));
        }

        return contracts
            .GroupBy(contract => contract.StatusCode)
            .Select(group => $"{group.Key}:{string.Join(',', group
                .SelectMany(contract => contract.ContentTypes)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal))}")
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    private static string[] ContentTypes(ProducesResponseTypeAttribute metadata)
    {
        var contentTypes = new MediaTypeCollection();
        ((IApiResponseMetadataProvider)metadata).SetContentTypes(contentTypes);
        return contentTypes.ToArray();
    }

    private static string ExpectedSecurityScheme(RouteEndpoint endpoint)
    {
        if (endpoint.Metadata.GetMetadata<RegistrationChallengeAuthenticationMetadata>() is not null)
        {
            return "registrationChallenge";
        }

        var policy = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>()
            .Select(value => value.Policy)
            .FirstOrDefault(value => value is not null) ?? string.Empty;

        return ControlPlaneJwtAuthenticationExtensions.IsPartnerMachinePolicy(policy)
            ? "partnerMachineBearer"
            : "humanBearer";
    }

    private static string ExpectedRatePolicy(string path, string method)
    {
        if (path.StartsWith("/api/initialization", StringComparison.Ordinal)
            || path.Contains("/registration", StringComparison.Ordinal)
                && !path.Contains("/registration-challenges", StringComparison.Ordinal))
        {
            return ControlPlaneApiPlatformExtensions.RegistrationRatePolicy;
        }

        return HttpMethods.IsGet(method)
            ? ControlPlaneApiPlatformExtensions.ReadRatePolicy
            : ControlPlaneApiPlatformExtensions.WriteRatePolicy;
    }

    private static string ExpectedTimeoutPolicy(string operationName, string method)
    {
        if (string.Equals(operationName, "ExportOperationalEvidence", StringComparison.Ordinal))
        {
            return ControlPlaneApiPlatformExtensions.EvidenceExportTimeoutPolicy;
        }

        if (operationName is
            "CreateEventDeploymentPreview"
            or "UpdateEventDeploymentPreview"
            or "CreateCoolifyConnection"
            or "ValidateCoolifyConnection"
            or "RotateCoolifyCredential"
            or "ListCoolifyProjects"
            or "ListCoolifyEnvironments"
            or "ListCoolifyServices"
            or "ListCoolifyRunningDeployments"
            or "ListCoolifyServers"
            or "BindExistingCoolifyResources"
            or "RefreshManagedEventInstanceStatus"
            or "ReconcileManagedInstanceProvider"
            or "CreateWebhookPortalAccess")
        {
            return ControlPlaneApiPlatformExtensions.ProviderOperationTimeoutPolicy;
        }

        return HttpMethods.IsGet(method)
            ? ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy
            : ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy;
    }

    private static string EnableRatePolicy(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName ?? string.Empty;

    private static string AuthorizationContract(RouteEndpoint endpoint) =>
        $"anonymous={endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null}" +
        $"|registration={endpoint.Metadata.GetMetadata<RegistrationChallengeAuthenticationMetadata>() is not null}" +
        $"|auth={string.Join(
            ";",
            endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>()
                .Select(data => $"schemes={data.AuthenticationSchemes ?? "-"},policy={data.Policy ?? "-"},roles={data.Roles ?? "-"}"))}";

    private static string Policy(string policy) =>
        $"anonymous=False|registration=False|auth=schemes=-,policy={policy},roles=-";

    private static Dictionary<string, (string Path, string Method, RouteEndpoint Endpoint, string Name)> BusinessRoutes(WebApplication app)
    {
        return ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Select(endpoint =>
            {
                var path = NormalizeRoutePath(endpoint.RoutePattern.RawText ?? endpoint.DisplayName ?? string.Empty);
                var method = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Single() ?? string.Empty;
                var name = endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName ?? string.Empty;
                return (Path: path, Method: method, Endpoint: endpoint, Name: name);
            })
            .Where(endpoint => endpoint.Path.StartsWith("/api/", StringComparison.Ordinal))
            .OrderBy(endpoint => endpoint.Path, StringComparer.Ordinal)
            .ThenBy(endpoint => endpoint.Method, StringComparer.Ordinal)
            .ToDictionary(endpoint => Key(endpoint.Path, endpoint.Method), endpoint => endpoint, StringComparer.Ordinal);
    }

    private static string NormalizeRoutePath(string path)
    {
        var normalized = Regex.Replace(path, @"\{([^}:]+):[^}]+\}", "{$1}");
        normalized = normalized.StartsWith('/') ? normalized : $"/{normalized}";
        return normalized.Length > 1 ? normalized.TrimEnd('/') : normalized;
    }

    private static bool IsHttpMethodName(string method) =>
        method is "get" or "post" or "put" or "patch" or "delete" or "head" or "options" or "trace";

    private static string Key(string path, string method) => $"{method} {path}";

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Event.ControlPlane.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new DirectoryNotFoundException("Could not locate Event.ControlPlane.slnx.");
    }
}
