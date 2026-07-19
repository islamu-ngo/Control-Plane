// ABOUTME: Locks the managed-instance and provider-reconciliation MVC action inventory and transport metadata.
// ABOUTME: Protects registration auth, response redaction, and the untouched challenge-cleanup worker boundary.

using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.OpenApi;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.Domain.Registration;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class Task17ManagedInstanceMvcContractTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    [Test]
    public async Task ManagedInstanceControllers_ExposeExactBaselineActionMetadata()
    {
        await using WebApplication app = BuildMvcApp();
        var routes = Routes(app);
        var apiDescriptions = ApiDescriptions(app);

        await Assert.That(routes.Keys.Order(StringComparer.Ordinal))
            .IsEquivalentTo(Expected.Keys.Order(StringComparer.Ordinal));
        foreach ((string key, ExpectedAction expected) in Expected)
        {
            RouteEndpoint endpoint = routes[key];
            await Assert.That(endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName)
                .IsEqualTo(expected.Name);
            await Assert.That(endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName)
                .IsEqualTo(expected.RatePolicy);
            await Assert.That(endpoint.Metadata.GetMetadata<RequestTimeoutAttribute>()?.PolicyName)
                .IsEqualTo(ExpectedTimeoutPolicy(key));
            await Assert.That(endpoint.Metadata.GetMetadata<IEndpointSummaryMetadata>()?.Summary)
                .IsEqualTo(expected.Summary);
            await Assert.That(endpoint.Metadata.GetMetadata<IEndpointDescriptionMetadata>()?.Description)
                .IsEqualTo(expected.Description);
            await Assert.That(ResponseContracts(endpoint))
                .IsEquivalentTo(ExpectedResponseContracts(expected));
            await Assert.That(HeaderNames(endpoint))
                .IsEquivalentTo(expected.HeaderNames);
            await Assert.That(RequiredHeaderNames(endpoint))
                .IsEquivalentTo(ExpectedRequiredHeaderNames(key));
            await Assert.That(RequiredApiHeaderNames(apiDescriptions[key]))
                .IsEquivalentTo(ExpectedRequiredHeaderNames(key));

            var mutation = endpoint.Metadata.GetMetadata<ControlPlaneMutationRelationMetadata>();
            await Assert.That(mutation?.Relation).IsEqualTo(expected.MutationRelation);
            await Assert.That(mutation?.Method).IsEqualTo(expected.MutationMethod);

            bool allowAnonymous = endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;
            bool hasRegistrationChallenge = endpoint.Metadata
                .GetMetadata<RegistrationChallengeAuthenticationMetadata>() is not null;
            var policies = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>()
                .Select(metadata => metadata.Policy)
                .OfType<string>()
                .ToArray();
            await Assert.That(allowAnonymous).IsEqualTo(expected.AllowAnonymous);
            await Assert.That(hasRegistrationChallenge).IsEqualTo(expected.RegistrationChallenge);
            await Assert.That(policies).IsEquivalentTo(expected.AuthorizationPolicies);
        }
    }

    [Test]
    public async Task ManagedInstanceResponses_ExcludeMachineCredentialAndSecretFields()
    {
        Assembly api = typeof(ControlPlaneApiPlatformExtensions).Assembly;
        string[] responseTypeNames =
        [
            "ManagedEventInstanceSummaryResource",
            "ManagedEventInstanceResource",
            "ManagedInstanceProviderBindingsResource",
            "ManagedInstanceRegistrationAcknowledgementResource",
            "ManagedEventInstanceStatusResource",
            "ProviderReconciliationResource",
            "ProviderReconciliationHistoryResource"
        ];

        foreach (string typeName in responseTypeNames)
        {
            Type? type = api.GetType($"Event.ControlPlane.API.ManagedInstances.{typeName}");
            await Assert.That(type).IsNotNull();
            string[] unsafeProperties = type!.GetProperties(BindingFlags.Instance | BindingFlags.Public)
                .Select(property => property.Name)
                .Where(name => name.Contains("Credential", StringComparison.OrdinalIgnoreCase)
                    || name.Contains("Secret", StringComparison.OrdinalIgnoreCase)
                    || name.Contains("Token", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            await Assert.That(unsafeProperties).IsEmpty();
        }
    }

    [Test]
    public async Task InvalidAndExpiredRegistrationChallenges_AreRejected()
    {
        var createdAt = DateTimeOffset.Parse("2026-07-16T00:00:00Z");
        byte[] challengeHash = SHA256.HashData("expected"u8);
        var invalidChallenge = RegistrationChallenge.CreateSha256(
            Guid.Parse("01981800-0000-7000-8000-000000000001"),
            null,
            Guid.Parse("01981800-0000-7000-8000-000000000002"),
            challengeHash,
            RegistrationChallenge.MaximumAttempts,
            createdAt,
            createdAt.AddMinutes(5));
        var expiredChallenge = RegistrationChallenge.CreateSha256(
            Guid.Parse("01981800-0000-7000-8000-000000000003"),
            null,
            Guid.Parse("01981800-0000-7000-8000-000000000004"),
            challengeHash,
            RegistrationChallenge.MaximumAttempts,
            createdAt,
            createdAt.AddMinutes(5));

        var invalid = invalidChallenge.TryConsume(
            SHA256.HashData("invalid"u8),
            createdAt.AddMinutes(1));
        var expired = expiredChallenge.TryConsume(
            challengeHash,
            expiredChallenge.ExpiresAt);

        await Assert.That(invalid).IsEqualTo(RegistrationChallengeResult.Rejected);
        await Assert.That(expired).IsEqualTo(RegistrationChallengeResult.Rejected);
    }

    [Test]
    public async Task ProviderReconciliation_RequiresHumanAuthorization()
    {
        await using WebApplication app = BuildMvcApp();
        RouteEndpoint endpoint = Routes(app)[
            "POST /api/managed-event-instances/{managedEventInstanceId}/provider:reconcile"];

        await Assert.That(endpoint.Metadata.GetMetadata<IAllowAnonymous>()).IsNull();
        await Assert.That(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>()
                .Select(data => data.Policy))
            .Contains(HumanOperatorPolicy);
        await Assert.That(endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()!.MethodInfo
                .GetCustomAttributes<ProducesResponseTypeAttribute>()
                .Select(metadata => metadata.StatusCode))
            .Contains(StatusCodes.Status401Unauthorized);
    }

    [Test]
    public async Task RegistrationChallengeCleanupWorker_RemainsByteIdenticalAndRegisteredOnce()
    {
        string workerPath = Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.API/ManagedInstances/RegistrationChallengeCleanupWorker.cs");
        string program = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.API/Program.cs"));
        string hash = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(workerPath)))
            .ToLowerInvariant();

        await Assert.That(hash)
            .IsEqualTo("c9d082a040ea41bc0942cf0155101e99fe73a13095581a406421317ba744e895");
        await Assert.That(Count(program, "AddRegistrationChallengeCleanupWorker(builder.Configuration)"))
            .IsEqualTo(1);
    }

    private static WebApplication BuildMvcApp()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Development
        });
        builder.Services.AddControlPlaneApiPlatform(builder.Configuration);
        builder.Services.AddSingleton<ISender>(_ => null!);
        builder.Services.AddControllers()
            .AddApplicationPart(typeof(ControlPlaneApiPlatformExtensions).Assembly);
        var app = builder.Build();
        app.MapControllers();
        return app;
    }

    private static string ExpectedTimeoutPolicy(string route) => route switch
    {
        "POST /api/managed-event-instances/{managedEventInstanceId}/provider-bindings/coolify"
            or "POST /api/managed-event-instances/{managedEventInstanceId}/status:refresh"
            or "POST /api/managed-event-instances/{managedEventInstanceId}/provider:reconcile" =>
            ControlPlaneApiPlatformExtensions.ProviderOperationTimeoutPolicy,
        _ when route.StartsWith(HttpMethods.Get, StringComparison.Ordinal) =>
            ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy,
        _ => ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy
    };

    private static Dictionary<string, RouteEndpoint> Routes(WebApplication app) =>
        ((IEndpointRouteBuilder)app).DataSources
        .SelectMany(source => source.Endpoints)
        .OfType<RouteEndpoint>()
        .Select(endpoint => new
        {
            Endpoint = endpoint,
            Path = Normalize(endpoint.RoutePattern.RawText ?? string.Empty),
            Method = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Single() ?? string.Empty
        })
        .Where(item => item.Path.StartsWith("/api/managed-event-instances", StringComparison.Ordinal))
        .ToDictionary(item => $"{item.Method} {item.Path}", item => item.Endpoint, StringComparer.Ordinal);

    private static Dictionary<string, ApiDescription> ApiDescriptions(WebApplication app) =>
        app.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>()
            .ApiDescriptionGroups.Items
            .SelectMany(group => group.Items)
            .Where(description => description.RelativePath?.StartsWith(
                "api/managed-event-instances",
                StringComparison.Ordinal) is true)
            .ToDictionary(
                description => $"{description.HttpMethod} {Normalize(description.RelativePath!)}",
                StringComparer.Ordinal);

    private static string Normalize(string path)
    {
        string normalized = Regex.Replace(path, @"\{([^}:]+):[^}]+\}", "{$1}");
        normalized = normalized.StartsWith('/') ? normalized : $"/{normalized}";
        return normalized.Length > 1 ? normalized.TrimEnd('/') : normalized;
    }

    private static int Count(string source, string value) =>
        source.Split(value, StringSplitOptions.None).Length - 1;

    private static string[] ResponseContracts(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()!.MethodInfo
            .GetCustomAttributes<ProducesResponseTypeAttribute>()
            .Select(attribute =>
            {
                var contentTypes = new MediaTypeCollection();
                ((IApiResponseMetadataProvider)attribute).SetContentTypes(contentTypes);
                return $"{attribute.StatusCode}:{string.Join(',', contentTypes)}";
            })
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static string[] ExpectedResponseContracts(ExpectedAction expected) =>
        expected.StatusCodes
            .Select((statusCode, index) =>
                $"{statusCode}:{(index == 0 ? "application/json" : "application/problem+json")}")
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static string[] HeaderNames(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()!.MethodInfo
            .GetParameters()
            .SelectMany(parameter => parameter.GetCustomAttributes<FromHeaderAttribute>())
            .Select(attribute => attribute.Name)
            .OfType<string>()
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static string[] RequiredHeaderNames(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()!.MethodInfo
            .GetParameters()
            .Where(parameter => parameter.GetCustomAttribute<BindRequiredAttribute>() is not null)
            .Select(parameter => parameter.GetCustomAttribute<FromHeaderAttribute>()?.Name)
            .OfType<string>()
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static string[] RequiredApiHeaderNames(ApiDescription description) =>
        description.ParameterDescriptions
            .Where(parameter => parameter.Source == BindingSource.Header && parameter.IsRequired)
            .Select(parameter => parameter.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static string[] ExpectedRequiredHeaderNames(string route) =>
        route switch
        {
            "POST /api/managed-event-instances/{managedEventInstanceId}/registration" =>
                ["X-Registration-Challenge"],
            "POST /api/managed-event-instances/{managedEventInstanceId}/redeploy" or
            "POST /api/managed-event-instances/{managedEventInstanceId}/restart" =>
                ["Idempotency-Key"],
            _ => []
        };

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

    private const string HumanOperatorPolicy = "control-plane-human-operator";

    private static readonly IReadOnlyDictionary<string, ExpectedAction> Expected =
        new Dictionary<string, ExpectedAction>(StringComparer.Ordinal)
        {
            ["GET /api/managed-event-instances"] = Human(
                "ListManagedEventInstances",
                "Lists managed Event instances owned by the active partner",
                ControlPlaneApiPlatformExtensions.ReadRatePolicy,
                [200, 400, 401, 403, 404]),
            ["POST /api/managed-event-instances/adopt"] = HumanMutation(
                "AdoptExistingEventInstance",
                "Adopts an existing SingleTenant Event instance without provisioning infrastructure",
                ControlPlaneApiPlatformExtensions.WriteRatePolicy,
                ControlPlaneMutationRelations.Adopt,
                [201, 400, 401, 403, 404, 409, 429]),
            ["GET /api/managed-event-instances/{managedEventInstanceId}"] = Human(
                "GetManagedEventInstance",
                "Gets one partner-owned managed Event instance",
                ControlPlaneApiPlatformExtensions.ReadRatePolicy,
                [200, 401, 403, 404, 429],
                "X-Support-Grant-ID"),
            ["POST /api/managed-event-instances/{managedEventInstanceId}/provider-bindings/coolify"] = HumanMutation(
                "BindExistingCoolifyResources",
                "Binds one verified pre-existing Coolify placement to a managed Event instance",
                ControlPlaneApiPlatformExtensions.WriteRatePolicy,
                ControlPlaneMutationRelations.BindProviderResources,
                [200, 400, 401, 403, 404, 409, 429, 503]),
            ["POST /api/managed-event-instances/{managedEventInstanceId}/registration-challenges"] = HumanMutation(
                "IssueManagedInstanceRegistrationChallenge",
                "Issues a single-use managed Event registration challenge",
                ControlPlaneApiPlatformExtensions.WriteRatePolicy,
                ControlPlaneMutationRelations.IssueRegistrationChallenge,
                [200, 400, 401, 403, 404, 409, 429]),
            ["POST /api/managed-event-instances/{managedEventInstanceId}/status:refresh"] = HumanMutation(
                "RefreshManagedEventInstanceStatus",
                "Refreshes bounded version, compatibility, and health state from Event",
                ControlPlaneApiPlatformExtensions.WriteRatePolicy,
                ControlPlaneMutationRelations.RefreshStatus,
                [200, 400, 401, 403, 404, 409, 429, 503],
                "X-Support-Grant-ID"),
            ["POST /api/managed-event-instances/{managedEventInstanceId}/redeploy"] = HumanMutation(
                "RedeployManagedEventInstance",
                "Schedules one durable Coolify service redeploy for a managed Event instance",
                ControlPlaneApiPlatformExtensions.WriteRatePolicy,
                ControlPlaneMutationRelations.Redeploy,
                [202, 400, 401, 403, 404, 409, 429],
                "Idempotency-Key"),
            ["POST /api/managed-event-instances/{managedEventInstanceId}/restart"] = HumanMutation(
                "RestartManagedEventInstance",
                "Schedules one durable Coolify service restart for a managed Event instance",
                ControlPlaneApiPlatformExtensions.WriteRatePolicy,
                ControlPlaneMutationRelations.Restart,
                [202, 400, 401, 403, 404, 409, 429],
                "Idempotency-Key"),
            ["POST /api/managed-event-instances/{managedEventInstanceId}/registration"] =
                new(
                    "CompleteManagedInstanceRegistration",
                    "Completes one retry-safe managed Event registration attempt",
                    "",
                    ControlPlaneApiPlatformExtensions.RegistrationRatePolicy,
                    [200, 400, 401, 404, 409, 429, 503],
                    ControlPlaneMutationRelations.CompleteRegistration,
                    HttpMethods.Post,
                    true,
                    true,
                    [],
                    ["X-Registration-Challenge"]),
            ["POST /api/managed-event-instances/{managedEventInstanceId}/provider:reconcile"] = HumanMutation(
                "ReconcileManagedInstanceProvider",
                "Persists bounded read-only Coolify desired-versus-observed evidence",
                ControlPlaneApiPlatformExtensions.WriteRatePolicy,
                ControlPlaneMutationRelations.ReconcileProvider,
                [200, 400, 401, 403, 404, 409, 429, 503]),
            ["GET /api/managed-event-instances/{managedEventInstanceId}/provider-reconciliations"] = Human(
                "GetProviderReconciliationHistory",
                "Gets bounded provider reconciliation snapshot history",
                ControlPlaneApiPlatformExtensions.ReadRatePolicy,
                [200, 400, 401, 403, 404, 429])
        };

    private static ExpectedAction Human(
        string name,
        string summary,
        string ratePolicy,
        IReadOnlyList<int> statusCodes,
        params string[] headerNames) =>
        new(name, summary, "", ratePolicy, statusCodes, null, null, false, false, [HumanOperatorPolicy], headerNames);

    private static ExpectedAction HumanMutation(
        string name,
        string summary,
        string ratePolicy,
        string relation,
        IReadOnlyList<int> statusCodes,
        params string[] headerNames) =>
        new(
            name,
            summary,
            "",
            ratePolicy,
            statusCodes,
            relation,
            HttpMethods.Post,
            false,
            false,
            [HumanOperatorPolicy],
            headerNames);

    private sealed record ExpectedAction(
        string Name,
        string Summary,
        string Description,
        string RatePolicy,
        IReadOnlyList<int> StatusCodes,
        string? MutationRelation,
        string? MutationMethod,
        bool AllowAnonymous,
        bool RegistrationChallenge,
        IReadOnlyList<string> AuthorizationPolicies,
        IReadOnlyList<string> HeaderNames);
}
