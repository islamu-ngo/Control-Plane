// ABOUTME: Guards the Task 12 authority, initialization, operator, support, and evidence MVC conversion.
// ABOUTME: Freezes all eighteen actions, policies, transport metadata, redaction, and HAL resources.

using System.Reflection;
using System.Text.Json;
using Asp.Versioning;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Evidence;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Initialization;
using Event.ControlPlane.API.Operators;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Support;
using Event.ControlPlane.Application.Features.Support;
using Event.ControlPlane.Domain.Support;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class Task12MvcConversionTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    private static readonly ControllerContract[] Controllers =
    [
        new(typeof(OperatorAuthorityController), "api/operator/authority", "Operators"),
        new(typeof(ControlPlaneInitializationController), "api/initialization", "Initialization"),
        new(typeof(OperatorAdministrationController), "api/operators", "Operators"),
        new(typeof(SupportGrantController), "api/support-grants", "Support Grants"),
        new(typeof(EvidenceController), "api/evidence", "Evidence")
    ];

    private static readonly ActionContract[] Actions =
    [
        new(typeof(OperatorAuthorityController), "Get", "GET", "", "GetOperatorAuthority", HumanOperator, Read, null, [200, 401, 403]),
        new(typeof(ControlPlaneInitializationController), "Get", "GET", "", "GetControlPlaneInitialization", HumanBootstrap, Registration, null, [200, 401, 403]),
        new(typeof(ControlPlaneInitializationController), "IssueProof", "POST", "proof", "IssueBootstrapProof", HumanBootstrap, Registration, "issue-bootstrap-proof", [200, 400, 401, 403, 409, 429, 504]),
        new(typeof(ControlPlaneInitializationController), "ClaimOwner", "POST", "owner", "ClaimFirstOwner", HumanBootstrap, Registration, "claim-first-owner", [200, 400, 401, 403, 409, 410, 429, 504]),
        new(typeof(ControlPlaneInitializationController), "RotateSecret", "POST", "secret", "RotateBootstrapSecret", HumanBootstrap, Registration, "rotate-bootstrap-secret", [204, 400, 401, 403, 409, 429, 504]),
        new(typeof(OperatorAdministrationController), "GetCurrent", "GET", "me", "GetCurrentOperatorEnrollment", HumanEnrollment, Read, null, [200, 401, 403, 404]),
        new(typeof(OperatorAdministrationController), "List", "GET", "", "ListOperatorAccounts", HumanOperator, Read, null, [200, 400, 401, 403]),
        new(typeof(OperatorAdministrationController), "Get", "GET", "{operatorAccountId:guid}", "GetOperatorAccount", HumanOperator, Read, null, [200, 401, 403, 404]),
        new(typeof(OperatorAdministrationController), "Activate", "POST", "{operatorAccountId:guid}/activate", "ActivateOperator", HumanOperator, Write, "activate", [200, 400, 401, 403, 404, 409]),
        new(typeof(OperatorAdministrationController), "Enable", "POST", "{operatorAccountId:guid}/enable", "EnableOperator", HumanOperator, Write, "enable", [200, 400, 401, 403, 404, 409]),
        new(typeof(OperatorAdministrationController), "Disable", "POST", "{operatorAccountId:guid}/disable", "DisableOperator", HumanOperator, Write, "disable", [200, 400, 401, 403, 404, 409]),
        new(typeof(OperatorAdministrationController), "GrantRole", "POST", "{operatorAccountId:guid}/roles/{role}/grant", "GrantOperatorRole", HumanOperator, Write, "grant-role", [200, 400, 401, 403, 404, 409]),
        new(typeof(OperatorAdministrationController), "RevokeRole", "POST", "{operatorAccountId:guid}/roles/{role}/revoke", "RevokeOperatorRole", HumanOperator, Write, "revoke-role", [200, 400, 401, 403, 404, 409]),
        new(typeof(SupportGrantController), "Create", "POST", "", "CreateSupportGrant", HumanOperator, Write, "create", [201, 400, 401, 403, 404, 409]),
        new(typeof(SupportGrantController), "List", "GET", "", "ListSupportGrants", HumanOperator, Read, null, [200, 400, 401, 403, 404]),
        new(typeof(SupportGrantController), "Get", "GET", "{supportGrantId:guid}", "GetSupportGrant", HumanOperator, Read, null, [200, 401, 403, 404]),
        new(typeof(SupportGrantController), "Revoke", "POST", "{supportGrantId:guid}/revoke", "RevokeSupportGrant", HumanOperator, Write, "revoke", [200, 400, 401, 403, 404, 409]),
        new(typeof(EvidenceController), "Export", "GET", "export", "ExportOperationalEvidence", HumanOperator, Read, null, [200, 400, 401, 403, 404, 429])
    ];

    private const string HumanOperator =
        ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy;
    private const string HumanBootstrap =
        ControlPlaneJwtAuthenticationExtensions.HumanBootstrapPolicy;
    private const string HumanEnrollment =
        ControlPlaneJwtAuthenticationExtensions.HumanEnrollmentPolicy;
    private const string Read = ControlPlaneApiPlatformExtensions.ReadRatePolicy;
    private const string Write = ControlPlaneApiPlatformExtensions.WriteRatePolicy;
    private const string Registration = ControlPlaneApiPlatformExtensions.RegistrationRatePolicy;

    [Test]
    public async Task ControllerActions_PreserveTheFrozenEighteenOperationContract()
    {
        await Assert.That(Actions).Count().IsEqualTo(18);
        await using WebApplication app = BuildMvcApp();
        IReadOnlyDictionary<string, RouteEndpoint> endpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName is { } name
                && Actions.Any(action => action.Name == name))
            .ToDictionary(
                endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName!,
                StringComparer.Ordinal);
        using JsonDocument openApi = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.API/schemas/openapi.json")));

        foreach (ControllerContract expected in Controllers)
        {
            await Assert.That(expected.Type.GetCustomAttribute<ApiControllerAttribute>()).IsNotNull();
            await Assert.That(expected.Type.GetCustomAttribute<ApiVersionNeutralAttribute>()).IsNotNull();
            await Assert.That(expected.Type.GetCustomAttribute<RouteAttribute>()?.Template)
                .IsEqualTo(expected.Route);
            await Assert.That(expected.Type.GetCustomAttributes().OfType<ITagsMetadata>()
                    .Single().Tags)
                .IsEquivalentTo(new[] { expected.Tag });
        }

        foreach (ActionContract expected in Actions)
        {
            MethodInfo action = expected.Controller.GetMethod(expected.Action)!;
            await Assert.That(action).IsNotNull();
            HttpMethodAttribute http = action.GetCustomAttributes<HttpMethodAttribute>().Single();
            await Assert.That(http.HttpMethods).IsEquivalentTo(new[] { expected.Method });
            await Assert.That(http.Template).IsEqualTo(expected.Template);
            await Assert.That(http.Name).IsEqualTo(expected.Name);

            string[] policies = action.GetCustomAttributes<AuthorizeAttribute>()
                .Concat(expected.Controller.GetCustomAttributes<AuthorizeAttribute>())
                .Select(attribute => attribute.Policy)
                .Where(policy => policy is not null)
                .Select(policy => policy!)
                .ToArray();
            await Assert.That(policies).IsEquivalentTo(new[] { expected.Policy });
            await Assert.That(action.GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName)
                .IsEqualTo(expected.RatePolicy);
            await Assert.That(action.GetCustomAttribute<RequestTimeoutAttribute>()?.PolicyName)
                .IsEqualTo(expected.Controller == typeof(EvidenceController)
                    ? ControlPlaneApiPlatformExtensions.EvidenceExportTimeoutPolicy
                    : expected.Method == HttpMethods.Get
                        ? ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy
                        : ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy);
            JsonElement operation = OpenApiOperation(openApi.RootElement, expected.Name);
            await Assert.That(action.GetCustomAttribute<EndpointSummaryAttribute>()?.Summary)
                .IsEqualTo(operation.GetProperty("summary").GetString());
            await Assert.That(action.GetCustomAttribute<EndpointDescriptionAttribute>()?.Description)
                .IsEqualTo(operation.TryGetProperty("description", out JsonElement description)
                    ? description.GetString()
                    : string.Empty);

            RouteEndpoint endpoint = endpoints[expected.Name];
            await Assert.That(endpoint.RoutePattern.RawText)
                .IsEqualTo(ExpectedRoute(expected));
            ProducesResponseTypeAttribute[] responses =
                action.GetCustomAttributes<ProducesResponseTypeAttribute>().ToArray();
            await Assert.That(responses.Select(response => response.StatusCode).Order())
                .IsEquivalentTo(expected.StatusCodes.Order());
            foreach (ProducesResponseTypeAttribute response in responses)
            {
                var contentTypes = new MediaTypeCollection();
                ((IApiResponseMetadataProvider)response).SetContentTypes(contentTypes);
                string[] expectedContentTypes = ExpectedContentTypes(expected, response.StatusCode);
                await Assert.That(contentTypes).IsEquivalentTo(expectedContentTypes);
            }

            ControlPlaneMutationRelationMetadata? mutation =
                action.GetCustomAttribute<ControlPlaneMutationRelationMetadata>();
            await Assert.That(mutation?.Relation).IsEqualTo(expected.MutationRelation);
            await Assert.That(mutation?.Method).IsEqualTo(
                expected.MutationRelation is null ? null : expected.Method);
        }

        int declaredActionCount = Controllers.Sum(controller => controller.Type
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Count(method => method.GetCustomAttributes<HttpMethodAttribute>().Any()));
        await Assert.That(declaredActionCount).IsEqualTo(18);

        ParameterInfo[] evidenceParameters = typeof(EvidenceController)
            .GetMethod(nameof(EvidenceController.Export))!
            .GetParameters();
        await Assert.That(evidenceParameters
                .Where(parameter => parameter.GetCustomAttribute<BindRequiredAttribute>() is not null)
                .Select(parameter => parameter.Name!))
            .IsEquivalentTo(new[] { "from", "to" });
    }

    [Test]
    public async Task FocusedFilesReplaceOnlyTheFiveOwnedEndpointModules()
    {
        string api = Path.Combine(RepositoryRoot, "src/Event.ControlPlane.API");
        string[] retired =
        [
            "Authentication/OperatorAuthorityEndpointExtensions.cs",
            "Initialization/ControlPlaneInitializationEndpointExtensions.cs",
            "Operators/OperatorAdministrationEndpointExtensions.cs",
            "Support/SupportGrantEndpointExtensions.cs",
            "Evidence/EvidenceEndpointExtensions.cs"
        ];
        foreach (string path in retired)
        {
            await Assert.That(File.Exists(Path.Combine(api, path))).IsFalse();
        }

        foreach (ControllerContract controller in Controllers)
        {
            string folder = controller.Type.Namespace!.Split('.').Last();
            await Assert.That(File.Exists(Path.Combine(api, folder, $"{controller.Type.Name}.cs")))
                .IsTrue();
        }
        object? headerName = typeof(SupportGrantHeaders)
            .GetField(nameof(SupportGrantHeaders.HeaderName))!
            .GetRawConstantValue();
        await Assert.That(headerName).IsEqualTo("X-Support-Grant-ID");
    }

    [Test]
    public async Task SupportGrantHalAndBootstrapContractsRemainStateAndSecretSafe()
    {
        SupportGrantResource active = SupportGrantResource.From(SupportGrant(canRevoke: true));
        SupportGrantResource closed = SupportGrantResource.From(SupportGrant(canRevoke: false));
        await Assert.That(active.Links.Keys).IsEquivalentTo(new[] { "self", "revoke" });
        await Assert.That(active.Links["revoke"].Href)
            .IsEqualTo($"/api/support-grants/{active.Id:D}/revoke");
        await Assert.That(active.Links["revoke"].Method).IsEqualTo(HttpMethods.Post);
        await Assert.That(closed.Links.Keys).IsEquivalentTo(new[] { "self" });

        const string canary = "task12-bootstrap-secret-canary";
        await Assert.That(new IssueBootstrapProofRequest(canary).ToString()).DoesNotContain(canary);
        await Assert.That(new ClaimFirstOwnerRequest(canary).ToString()).DoesNotContain(canary);
        await Assert.That(new RotateBootstrapSecretRequest(canary, canary).ToString())
            .DoesNotContain(canary);
    }

    private static string[] ExpectedContentTypes(ActionContract action, int statusCode) =>
        statusCode == StatusCodes.Status204NoContent
            ? []
            : action.Controller == typeof(EvidenceController) && statusCode == StatusCodes.Status200OK
                ? ["application/x-ndjson"]
                : statusCode is >= 200 and < 300
                    ? ["application/json"]
                    : ["application/problem+json"];

    private static string ExpectedRoute(ActionContract action)
    {
        string root = Controllers.Single(controller => controller.Type == action.Controller).Route;
        return string.IsNullOrEmpty(action.Template) ? root : $"{root}/{action.Template}";
    }

    private static WebApplication BuildMvcApp()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Development
        });
        builder.Services.AddControlPlaneApiPlatform(builder.Configuration);
        builder.Services.AddControllers()
            .AddApplicationPart(typeof(OperatorAuthorityController).Assembly);
        builder.Services.AddSingleton<ISender>(_ => null!);
        WebApplication app = builder.Build();
        app.MapControllers();
        return app;
    }

    private static JsonElement OpenApiOperation(JsonElement root, string operationId) =>
        root.GetProperty("paths")
            .EnumerateObject()
            .SelectMany(path => path.Value.EnumerateObject())
            .Where(operation => operation.Value.TryGetProperty("operationId", out JsonElement id)
                && id.GetString() == operationId)
            .Select(operation => operation.Value)
            .Single();

    private static SupportGrantView SupportGrant(bool canRevoke) =>
        new(
            Guid.Parse("01981800-0000-7000-8000-000000000001"),
            Guid.Parse("01981800-0000-7000-8000-000000000002"),
            Guid.Parse("01981800-0000-7000-8000-000000000003"),
            Guid.Parse("01981800-0000-7000-8000-000000000004"),
            "operator-subject",
            "TASK-12",
            "A bounded support reason.",
            SupportAccessMode.ReadOnly,
            [SupportGrantAction.ReadManagedInstance],
            canRevoke ? SupportGrantStatus.Active : SupportGrantStatus.Revoked,
            canRevoke,
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch.AddHours(1),
            DateTimeOffset.UnixEpoch,
            canRevoke ? null : DateTimeOffset.UnixEpoch.AddMinutes(30),
            null,
            canRevoke ? null : "operator-subject",
            canRevoke ? null : "closed");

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

    private sealed record ControllerContract(Type Type, string Route, string Tag);

    private sealed record ActionContract(
        Type Controller,
        string Action,
        string Method,
        string Template,
        string Name,
        string Policy,
        string RatePolicy,
        string? MutationRelation,
        IReadOnlyList<int> StatusCodes);
}
