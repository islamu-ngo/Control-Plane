// ABOUTME: Verifies MVC distinguishes invalid request shape from malformed or contract-breaking JSON.
// ABOUTME: Exercises syntax, enum, unknown, duplicate, internal JSON, and safe logging paths over loopback HTTP.

using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Initialization;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.API.Support;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Features.Initialization;
using Event.ControlPlane.Application.Persistence;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class ControlPlaneMvcModelStateParityTests
{
    private const string Canary = "task12-secret-canary";
    private const string CorrelationId = "task12-http-contract";
    private const string ProbeTimeoutPolicy = "task12-probe-timeout";
    private const string InvalidRequestType = "urn:event-control-plane:problem:invalid_request";
    private const string InvalidRequestDetail =
        "The request body, headers, or route values are invalid.";
    private const string InvalidJsonType = "urn:event-control-plane:problem:invalid_json";

    [Test]
    public async Task MissingOrMalformedSupportGrantBody_ReturnsStableRequestOrJsonProblem()
    {
        await using WebApplication app = await StartAppAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };

        using HttpResponseMessage missing = await client.PostAsync(
            "/api/support-grants",
            new StringContent(string.Empty, Encoding.UTF8, "application/json"));
        await AssertInvalidRequestAsync(missing);

        const string valid = """
            {
              "customerAccountId": "01981f71-0000-7000-8000-000000000011",
              "managedEventInstanceId": "01981f71-0000-7000-8000-000000000012",
              "ticketReference": "SUP-42",
              "reason": "Bounded investigation",
              "accessMode": "readOnly",
              "actions": ["readManagedInstance"],
              "expiresAt": "2026-07-20T12:00:00Z"
            }
            """;
        using HttpResponseMessage malformed = await client.PostAsync(
            "/api/support-grants",
            new StringContent("{ \"reason\": ", Encoding.UTF8, "application/json"));
        await AssertProblemAsync(malformed, InvalidJsonType, "Invalid JSON", "invalid_json");

        using HttpResponseMessage invalidEnum = await client.PostAsync(
            "/api/support-grants",
            new StringContent(valid.Replace(
                "\"accessMode\": \"readOnly\"",
                "\"accessMode\": \"not-a-support-mode\"",
                StringComparison.Ordinal), Encoding.UTF8, "application/json"));
        await AssertProblemAsync(invalidEnum, InvalidJsonType, "Invalid JSON", "invalid_json");

        using HttpResponseMessage unknownMember = await client.PostAsync(
            "/api/support-grants",
            new StringContent(valid.Replace(
                "\"reason\": \"Bounded investigation\"",
                "\"reason\": \"Bounded investigation\", \"unknownCanary\": \"must-not-echo\"",
                StringComparison.Ordinal), Encoding.UTF8, "application/json"));
        await AssertProblemAsync(unknownMember, InvalidJsonType, "Invalid JSON", "invalid_json");

        using HttpResponseMessage duplicateMember = await client.PostAsync(
            "/api/support-grants",
            new StringContent(valid.Replace(
                "\"ticketReference\": \"SUP-42\"",
                "\"ticketReference\": \"SUP-42\", \"ticketReference\": \"must-not-echo\"",
                StringComparison.Ordinal), Encoding.UTF8, "application/json"));
        await AssertProblemAsync(duplicateMember, InvalidJsonType, "Invalid JSON", "invalid_json");
    }

    [Test]
    public async Task DeploymentDurabilityNumericAndUnknownModes_ReturnSecretSafeInvalidJson()
    {
        await using WebApplication app = await StartAppAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        const string request = """
            {
              "customerAccountId": "01981f71-0000-7000-8000-000000000021",
              "infrastructureConnectionId": "01981f71-0000-7000-8000-000000000022",
              "displayName": "Durability contract",
              "specification": {
                "schemaVersion": 3,
                "eventDeploymentMode": "singleTenant",
                "infrastructurePlacement": "existingManagedResources",
                "releaseChannel": "stable",
                "eventVersion": "1.2.3",
                "publicBaseUri": "https://events.example.test",
                "tenantHostname": "*.events.example.test",
                "adminHostname": "admin.events.example.test",
                "targetServerUuid": "server-uuid",
                "existingProjectUuid": "shared-project",
                "resourceProfile": "standard",
                "keycloakMode": "external",
                "externalKeycloakEndpoint": "https://identity.example.test",
                "externalKeycloakRealm": "ISLAMU",
                "storageMode": "localPersistent",
                "externalStorageEndpoint": null,
                "emailMode": "disabled",
                "smtpHost": null,
                "smtpPort": null,
                "backupProfile": "standard7Days",
                "locationPrivacyErasureDurabilityMode": "applicationDatabase",
                "secrets": {
                  "databaseCredentials": "secret://database/primary",
                  "setupToken": "secret://setup/token",
                  "keycloakClientSecret": "secret://keycloak/client"
                }
              }
            }
            """;

        using HttpResponseMessage numeric = await client.PostAsync(
            "/api/event-deployments/preview",
            new StringContent(request.Replace(
                "\"applicationDatabase\"",
                "1",
                StringComparison.Ordinal), Encoding.UTF8, "application/json"));
        await AssertProblemAsync(numeric, InvalidJsonType, "Invalid JSON", "invalid_json");

        using HttpResponseMessage unknown = await client.PostAsync(
            "/api/event-deployments/preview",
            new StringContent(request.Replace(
                "\"applicationDatabase\"",
                $"\"{Canary}\"",
                StringComparison.Ordinal), Encoding.UTF8, "application/json"));
        await AssertProblemAsync(unknown, InvalidJsonType, "Invalid JSON", "invalid_json");
        await Assert.That(await unknown.Content.ReadAsStringAsync()).DoesNotContain(Canary);
    }

    [Test]
    public async Task ErrorMatrix_ReturnsCompleteSecretSafeProblemsOverLoopbackHttp()
    {
        await using WebApplication app = await StartAppAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };

        await AssertProbeAsync(client, "/contract/status/401", HttpStatusCode.Unauthorized, "http-401");
        await AssertProbeAsync(client, "/contract/status/403", HttpStatusCode.Forbidden, "http-403");
        await AssertProbeAsync(client, "/contract/status/404", HttpStatusCode.NotFound, "http-404");
        await AssertProbeAsync(client, "/contract/concurrency", HttpStatusCode.Conflict, "concurrency_conflict");
        await AssertProbeAsync(
            client,
            "/contract/unexpected",
            HttpStatusCode.InternalServerError,
            "unexpected_error",
            "unexpected");
        await AssertProbeAsync(client, "/contract/dependency", HttpStatusCode.ServiceUnavailable, "dependency_unavailable");
        await AssertProbeAsync(client, "/contract/timeout", HttpStatusCode.GatewayTimeout, "request_timeout");
        await AssertProbeAsync(
            client,
            "/contract/validation",
            HttpStatusCode.BadRequest,
            "validation_failed",
            "validation");
        await AssertProbeAsync(
            client,
            "/contract/commit-unknown",
            HttpStatusCode.InternalServerError,
            "transaction_commit_unknown");
        await AssertProbeAsync(
            client,
            "/contract/internal-json",
            HttpStatusCode.InternalServerError,
            "unexpected_error",
            "unexpected");
        await AssertProbeAsync(
            client,
            "/contract/application-result",
            HttpStatusCode.Conflict,
            "contract_application_failure");
        await AssertProbeAsync(
            client,
            "/contract/bootstrap-result",
            HttpStatusCode.Conflict,
            "bootstrap_closed");

        for (var requestNumber = 0; requestNumber < 10; requestNumber++)
        {
            using HttpResponseMessage accepted = await client.SendAsync(Request(HttpMethod.Get, "/contract/rate"));
            await Assert.That(accepted.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        }

        using HttpResponseMessage limited = await client.SendAsync(Request(HttpMethod.Get, "/contract/rate"));
        await AssertProblemAsync(
            limited,
            HttpStatusCode.TooManyRequests,
            "urn:event-control-plane:problem:rate-limit",
            "Too Many Requests",
            "rate_limit_exceeded",
            "/contract/rate",
            CorrelationId);
    }

    [Test]
    public async Task HandledFailures_LogOnlyRedactedDiagnostics()
    {
        var sink = new RecordingLogSink();
        await using WebApplication app = await StartAppAsync(sink);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };

        await AssertProbeAsync(
            client,
            "/contract/validation-canary",
            HttpStatusCode.BadRequest,
            "validation_failed",
            "validation");
        await AssertProbeAsync(
            client,
            "/contract/internal-json-canary",
            HttpStatusCode.InternalServerError,
            "unexpected_error",
            "unexpected");
        await AssertProbeAsync(
            client,
            "/contract/commit-unknown",
            HttpStatusCode.InternalServerError,
            "transaction_commit_unknown");

        string logs = sink.Render();
        await Assert.That(logs).Contains("Request validation failed");
        await Assert.That(logs).Contains("System.Text.Json.JsonException");
        await Assert.That(logs).Contains("transaction_commit_unknown");
        await Assert.That(logs).DoesNotContain(Canary);
    }

    private static async Task AssertInvalidRequestAsync(HttpResponseMessage response)
        => await AssertProblemAsync(
            response,
            InvalidRequestType,
            "Invalid Request",
            "invalid_request",
            InvalidRequestDetail);

    private static async Task AssertProblemAsync(
        HttpResponseMessage response,
        string type,
        string title,
        string code,
        string? detail = null)
    {
        string body = await response.Content.ReadAsStringAsync();
        using JsonDocument problem = JsonDocument.Parse(body);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That(response.Content.Headers.ContentType?.MediaType)
            .IsEqualTo("application/problem+json");
        await Assert.That(problem.RootElement.GetProperty("type").GetString())
            .IsEqualTo(type);
        await Assert.That(problem.RootElement.GetProperty("title").GetString())
            .IsEqualTo(title);
        await Assert.That(problem.RootElement.GetProperty("status").GetInt32())
            .IsEqualTo(StatusCodes.Status400BadRequest);
        if (detail is not null)
        {
            await Assert.That(problem.RootElement.GetProperty("detail").GetString())
                .IsEqualTo(detail);
        }
        await Assert.That(problem.RootElement.GetProperty("code").GetString())
            .IsEqualTo(code);
        await Assert.That(body).DoesNotContain("must-not-echo");
    }

    private static async Task AssertProbeAsync(
        HttpClient client,
        string path,
        HttpStatusCode status,
        string code,
        string? typeCode = null)
    {
        using HttpResponseMessage response = await client.SendAsync(Request(HttpMethod.Get, path));
        await AssertProblemAsync(
            response,
            status,
            $"urn:event-control-plane:problem:{typeCode ?? code}",
            response.ReasonPhrase ?? string.Empty,
            code,
            path,
            CorrelationId,
            assertTitle: false);
    }

    private static async Task AssertProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        string type,
        string title,
        string code,
        string instance,
        string correlationId,
        bool assertTitle = true)
    {
        string body = await response.Content.ReadAsStringAsync();
        using JsonDocument problem = JsonDocument.Parse(body);
        JsonElement root = problem.RootElement;

        await Assert.That(response.StatusCode).IsEqualTo(status);
        await Assert.That(response.Content.Headers.ContentType?.MediaType)
            .IsEqualTo("application/problem+json");
        await Assert.That(root.GetProperty("type").GetString()).IsEqualTo(type);
        if (assertTitle)
        {
            await Assert.That(root.GetProperty("title").GetString()).IsEqualTo(title);
        }
        await Assert.That(root.GetProperty("status").GetInt32()).IsEqualTo((int)status);
        await Assert.That(root.GetProperty("code").GetString()).IsEqualTo(code);
        await Assert.That(root.GetProperty("detail").GetString()).IsNotNullOrWhiteSpace();
        await Assert.That(root.GetProperty("instance").GetString()).IsEqualTo(instance);
        await Assert.That(root.GetProperty("traceId").GetString()).IsNotNullOrWhiteSpace();
        await Assert.That(root.GetProperty("correlationId").GetString()).IsEqualTo(correlationId);
        await Assert.That(root.GetProperty("timestamp").GetDateTimeOffset()).IsNotEqualTo(default);
        await Assert.That(response.Headers.GetValues(ControlPlaneApiPlatformExtensions.CorrelationHeader).Single())
            .IsEqualTo(correlationId);
        await Assert.That(body).DoesNotContain(Canary);
    }

    private static HttpRequestMessage Request(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Add(ControlPlaneApiPlatformExtensions.CorrelationHeader, CorrelationId);
        return request;
    }

    private static async Task<WebApplication> StartAppAsync(ILogEventSink? sink = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Development
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Host.UseSerilog((_, _, configuration) =>
        {
            if (sink is null)
            {
                configuration.MinimumLevel.Fatal().WriteTo.Console();
            }
            else
            {
                configuration.MinimumLevel.Information().WriteTo.Sink(sink);
            }
        }, preserveStaticLogger: true);
        builder.Services.AddControlPlaneApiPlatform(builder.Configuration);
        builder.Services.AddRequestTimeouts(options => options.AddPolicy(
            ProbeTimeoutPolicy,
            new RequestTimeoutPolicy
            {
                Timeout = TimeSpan.FromMilliseconds(25),
                TimeoutStatusCode = StatusCodes.Status504GatewayTimeout,
                WriteTimeoutResponse = ControlPlaneApiPlatformExtensions.WriteTimeoutProblemAsync
            }));
        builder.Services.AddAuthorizationBuilder()
            .AddPolicy(
                ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy,
                policy => policy.RequireAssertion(_ => true));
        builder.Services.AddSingleton<ICurrentActor, Task11CurrentActor>();
        builder.Services.AddSingleton<ICerbosDecisionClient>(
            new Task11RecordingDecisionClient(Task11DecisionMode.Allow));
        builder.Services.AddMediatR(configuration =>
            configuration.RegisterServicesFromAssemblyContaining<ControlPlaneMvcModelStateParityTests>());
        builder.Services.AddControllers()
            .AddApplicationPart(typeof(SupportGrantController).Assembly);

        WebApplication app = builder.Build();
        app.UseControlPlaneApiPlatform();
        app.MapControllers();
        app.MapGet("/contract/status/{status:int}", (int status) =>
            global::Microsoft.AspNetCore.Http.Results.StatusCode(status));
        app.MapGet("/contract/concurrency", () => Task.FromException(
            new UnitOfWorkConcurrencyException(new InvalidOperationException(Canary))));
        app.MapGet("/contract/unexpected", () => Task.FromException(new InvalidOperationException(Canary)));
        app.MapGet("/contract/dependency", () => Task.FromException(
            new RequestAuthorizationException(new ApplicationError(
                "dependency_unavailable",
                ApplicationErrorCategory.Dependency,
                "The dependency is unavailable."))));
        app.MapGet("/contract/validation", () => Task.FromException(
            new ValidationException([new ValidationFailure("field", "The value is invalid.")])));
        app.MapGet("/contract/commit-unknown", () => Task.FromException(
            new TransactionCommitUnknownException(new IOException(Canary))));
        app.MapGet("/contract/internal-json", () =>
            new DeploymentSpecificationCanonicalizer().ReadPreview("{"));
        app.MapGet("/contract/internal-json-canary", () =>
        {
            try
            {
                return new DeploymentSpecificationCanonicalizer().ReadPreview("{");
            }
            catch (JsonException exception)
            {
                throw new JsonException(Canary, exception);
            }
        });
        app.MapGet("/contract/validation-canary", () => Task.FromException(
            new ValidationException(Canary)));
        app.MapGet("/contract/application-result", () =>
            CommandResult<string>.Failed(new ApplicationError(
                    "contract_application_failure",
                    ApplicationErrorCategory.Conflict,
                    "The application operation conflicted with current state."))
                .ToHttpResult(TypedResults.Ok));
        app.MapGet("/contract/bootstrap-result", () =>
            BootstrapHttpResults.Issue(new BootstrapProofIssueResult(BootstrapProofIssueStatus.Closed)));
        app.MapGet("/contract/rate", () => global::Microsoft.AspNetCore.Http.Results.NoContent())
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.RegistrationRatePolicy);
        app.MapGet("/contract/timeout", async (HttpContext context) =>
                await Task.Delay(Timeout.InfiniteTimeSpan, context.RequestAborted))
            .WithRequestTimeout(ProbeTimeoutPolicy);
        await app.StartAsync();
        return app;
    }

    private sealed class RecordingLogSink : ILogEventSink
    {
        private readonly ConcurrentQueue<LogEvent> _events = new();

        public void Emit(LogEvent logEvent) => _events.Enqueue(logEvent);

        public string Render() => string.Join(
            '\n',
            _events.Select(logEvent => string.Join(
                ' ',
                logEvent.RenderMessage(),
                logEvent.Exception?.ToString(),
                string.Join(' ', logEvent.Properties.Values))));
    }
}
