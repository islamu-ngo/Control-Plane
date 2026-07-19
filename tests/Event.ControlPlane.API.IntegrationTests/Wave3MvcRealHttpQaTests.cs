// ABOUTME: Exercises one real Kestrel failure or streaming route for each Wave 3 MVC conversion task.
// ABOUTME: Proves authorization short-circuits, RFC7807 stability, NDJSON headers, and secret redaction.

using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Partners;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Customers;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Features.Evidence;
using Event.ControlPlane.Application.Features.InfrastructureConnections;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Features.Operations;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Webhooks;
using Event.ControlPlane.Domain.Registration;
using MediatR;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Serilog;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class Wave3MvcRealHttpQaTests
{
    private const string HumanAuthorization = "Wave3 human";
    private const string HumanWithoutScopeAuthorization = "Wave3 no-scope";
    private const string PartnerAuthorization = "Wave3 partner";

    [Test]
    public async Task Task12_UnauthenticatedMutationStopsBeforeDispatch_AndEvidenceStreamsNdjson()
    {
        var fixture = await StartAppAsync();
        await using WebApplication app = fixture.App;
        using HttpClient client = fixture.Client;

        using HttpResponseMessage unauthorized = await client.PostAsync(
            "/api/support-grants/01981f71-0000-7000-8000-000000000001/revoke",
            Json("{}"));
        await AssertProblemAsync(unauthorized, HttpStatusCode.Unauthorized, "http-401");
        await Assert.That(fixture.Sender.Requests).IsEmpty();

        using var export = new HttpRequestMessage(
            HttpMethod.Get,
            "/api/evidence/export?from=2026-07-15T00%3A00%3A00Z&to=2026-07-16T00%3A00%3A00Z");
        export.Headers.Authorization = AuthenticationHeaderValue.Parse(HumanAuthorization);
        using HttpResponseMessage response = await client.SendAsync(
            export,
            HttpCompletionOption.ResponseHeadersRead);
        string body = await response.Content.ReadAsStringAsync();

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(response.Content.Headers.ContentType?.MediaType)
            .IsEqualTo("application/x-ndjson");
        await Assert.That(response.Content.Headers.ContentLength)
            .IsEqualTo(Encoding.UTF8.GetByteCount(Task11MvcFixtureState.NdjsonBody));
        await Assert.That(response.Content.Headers.ContentDisposition?.FileName)
            .IsEqualTo("control-plane-evidence-20260715-20260716.ndjson");
        await Assert.That(response.Headers.GetValues("X-Evidence-Record-Count").Single())
            .IsEqualTo("2");
        await Assert.That(response.Headers.GetValues("X-Evidence-Byte-Count").Single())
            .IsEqualTo(Encoding.UTF8.GetByteCount(Task11MvcFixtureState.NdjsonBody).ToString());
        await Assert.That(response.Headers.GetValues("X-Evidence-Truncated").Single())
            .IsEqualTo("true");
        await Assert.That(response.Headers.GetValues("X-Evidence-Max-Records").Single())
            .IsEqualTo("1000");
        await Assert.That(response.Headers.GetValues("X-Evidence-Max-Bytes").Single())
            .IsEqualTo("1048576");
        await Assert.That(body).IsEqualTo(Task11MvcFixtureState.NdjsonBody);
        await Assert.That(fixture.Sender.Requests).Count().IsEqualTo(1);
        await Assert.That(fixture.Sender.Requests.Single())
            .IsTypeOf<ExportOperationalEvidenceQuery>();
    }

    [Test]
    public async Task Task13_UnknownCustomerInputReturnsStableInvalidJsonBeforeDispatch()
    {
        const string canary = "wave3-task13-input-canary";
        var fixture = await StartAppAsync();
        await using WebApplication app = fixture.App;
        using HttpClient client = fixture.Client;
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/customers")
        {
            Content = Json($$"""
                {
                  "displayName": "Customer",
                  "undeclaredSecret": "{{canary}}"
                }
                """)
        };
        request.Headers.Authorization = AuthenticationHeaderValue.Parse(HumanAuthorization);
        request.Headers.Add("Idempotency-Key", "wave3-task13");

        using HttpResponseMessage response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_json", canary);
        await Assert.That(fixture.Sender.Requests).IsEmpty();

        using var conflictRequest = new HttpRequestMessage(
            HttpMethod.Put,
            "/api/customers/01981f71-0000-7000-8000-000000000013")
        {
            Content = Json("""
                {
                  "expectedRevision": 1,
                  "displayName": "Updated Customer"
                }
                """)
        };
        conflictRequest.Headers.Authorization = AuthenticationHeaderValue.Parse(HumanAuthorization);
        conflictRequest.Headers.Add("Idempotency-Key", "wave3-task13-conflict");

        using HttpResponseMessage conflict = await client.SendAsync(conflictRequest);

        await AssertProblemAsync(
            conflict,
            HttpStatusCode.Conflict,
            "customer_revision_mismatch");
        await Assert.That(fixture.Sender.Requests).Count().IsEqualTo(1);
        await Assert.That(fixture.Sender.Requests.Single())
            .IsTypeOf<UpdateCustomerAccountCommand>();
    }

    [Test]
    public async Task Task18_NestedUnknownInputReturnsStableInvalidJsonBeforeDispatch()
    {
        const string canary = "wave3-task18-nested-canary";
        var fixture = await StartAppAsync();
        await using WebApplication app = fixture.App;
        using HttpClient client = fixture.Client;
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/client-onboarding")
        {
            Content = Json($$"""
                {
                  "customerAccountId": "01981f71-0000-7000-8000-000000000021",
                  "externalSource": "partner",
                  "externalReference": "nested-contract",
                  "profileRevision": 1,
                  "expectedProfileHash": "profile-hash",
                  "fulfillmentMode": "tenantInExistingInstance",
                  "infrastructurePlacement": null,
                  "targetManagedInstanceId": null,
                  "tenant": {
                    "tenantName": "Nested contract",
                    "tenantSlug": "nested-contract",
                    "administrator": null,
                    "unknownNestedValue": "{{canary}}"
                  }
                }
                """)
        };
        request.Headers.Authorization = AuthenticationHeaderValue.Parse(PartnerAuthorization);
        request.Headers.Add("Idempotency-Key", "wave3-task18-nested");

        using HttpResponseMessage response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_json", canary);
        await Assert.That(fixture.Sender.Requests).IsEmpty();
    }

    [Test]
    public async Task Task14_HumanWithoutOperatorScopeCannotReachFleetDispatch()
    {
        var fixture = await StartAppAsync();
        await using WebApplication app = fixture.App;
        using HttpClient client = fixture.Client;
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/fleet");
        request.Headers.Authorization = AuthenticationHeaderValue.Parse(
            HumanWithoutScopeAuthorization);

        using HttpResponseMessage response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "http-403");
        await Assert.That(fixture.Sender.Requests).IsEmpty();
    }

    [Test]
    public async Task Task15_CoolifyDependencyFailureDoesNotEchoRotatedCredential()
    {
        const string canary = "wave3-task15-credential-canary";
        var fixture = await StartAppAsync();
        await using WebApplication app = fixture.App;
        using HttpClient client = fixture.Client;
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/infrastructure-connections/coolify/01981f71-0000-7000-8000-000000000015/rotate-credential")
        {
            Content = Json($$"""
                {
                  "tokenPermissions": ["read"],
                  "credential": "{{canary}}"
                }
                """)
        };
        request.Headers.Authorization = AuthenticationHeaderValue.Parse(HumanAuthorization);

        using HttpResponseMessage response = await client.SendAsync(request);

        await AssertProblemAsync(
            response,
            HttpStatusCode.ServiceUnavailable,
            "coolify_provider_unavailable",
            canary);
        await Assert.That(fixture.Sender.Requests).Count().IsEqualTo(1);
        await Assert.That(fixture.Sender.Requests.Single())
            .IsTypeOf<RotateCoolifyCredentialCommand>();
        await Assert.That(fixture.Sender.LastRequestText).Contains("[REDACTED]");
        await Assert.That(fixture.Sender.LastRequestText).DoesNotContain(canary);
    }

    [Test]
    public async Task Task16_ProvisionReplayConflictSerializesStablePreconditionCode()
    {
        var fixture = await StartAppAsync();
        await using WebApplication app = fixture.App;
        using HttpClient client = fixture.Client;
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/event-deployments/01981f71-0000-7000-8000-000000000016/revisions/1/provision")
        {
            Content = Json("""
                {
                  "specificationHash": "specification-hash",
                  "previewHash": "preview-hash"
                }
                """)
        };
        request.Headers.Authorization = AuthenticationHeaderValue.Parse(HumanAuthorization);
        request.Headers.Add("Idempotency-Key", "wave3-replayed-key");

        using HttpResponseMessage response = await client.SendAsync(request);

        await AssertProblemAsync(
            response,
            HttpStatusCode.Conflict,
            "idempotency_key_conflict");
        await Assert.That(fixture.Sender.Requests).Count().IsEqualTo(1);
        await Assert.That(fixture.Sender.Requests.Single())
            .IsTypeOf<ProvisionApprovedRevisionCommand>();
    }

    [Test]
    public async Task Task17_MissingRegistrationChallengeRejectsSecretsBeforeDispatch()
    {
        const string canary = "wave3-task17-registration-secret-canary";
        const string managedInstanceId = "01981f71-0000-7000-8000-000000000017";
        var fixture = await StartAppAsync();
        await using WebApplication app = fixture.App;
        using HttpClient client = fixture.Client;
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/managed-event-instances/{managedInstanceId}/registration")
        {
            Content = Json($$"""
                {
                  "registrationAttemptId": "01981f71-0000-7000-8000-000000000018",
                  "managedInstanceId": "{{managedInstanceId}}",
                  "eventInstanceId": "01981f71-0000-7000-8000-000000000019",
                  "requestHash": "request-hash",
                  "managementApiVersion": "1.0",
                  "eventVersion": "1.2.3",
                  "deploymentMode": "singleTenant",
                  "eventToControlPlaneCredential": {
                    "keyId": "event-to-control-plane",
                    "secret": "{{canary}}",
                    "scopes": ["status:write"],
                    "expiresAt": "2026-07-17T00:00:00Z"
                  },
                  "controlPlaneToEventCredential": {
                    "keyId": "control-plane-to-event",
                    "secret": "{{canary}}",
                    "scopes": ["management:read"],
                    "expiresAt": "2026-07-17T00:00:00Z"
                  }
                }
                """)
        };

        using HttpResponseMessage response = await client.SendAsync(request);

        await AssertProblemAsync(
            response,
            HttpStatusCode.Unauthorized,
            "registration_challenge_invalid",
            canary);
        await Assert.That(fixture.Sender.Requests).IsEmpty();

        using HttpResponseMessage reconciliation = await client.PostAsync(
            $"/api/managed-event-instances/{managedInstanceId}/provider:reconcile",
            content: null);

        await AssertProblemAsync(reconciliation, HttpStatusCode.Unauthorized, "http-401");
        await Assert.That(fixture.Sender.Requests).IsEmpty();
    }

    [Test]
    public async Task Task18_WebhookPortalDependencyFailureIsNoStoreAndSecretSafe()
    {
        const string canary = Wave3SenderProxy.ProviderCanary;
        var fixture = await StartAppAsync();
        await using WebApplication app = fixture.App;
        using HttpClient client = fixture.Client;
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/portal-access");
        request.Headers.Authorization = AuthenticationHeaderValue.Parse(PartnerAuthorization);

        using HttpResponseMessage response = await client.SendAsync(request);

        await AssertProblemAsync(
            response,
            HttpStatusCode.ServiceUnavailable,
            "svix_unavailable",
            canary,
            "token",
            "secret");
        await Assert.That(response.Headers.CacheControl?.NoStore).IsTrue();
        await Assert.That(response.Headers.Pragma.Select(value => value.Name))
            .Contains("no-cache");
        await Assert.That(fixture.Sender.Requests).Count().IsEqualTo(1);
        await Assert.That(fixture.Sender.Requests.Single())
            .IsTypeOf<CreateWebhookPortalAccessCommand>();
    }

    [Test]
    public async Task RegistrationChallengeSuccess_IsNotCacheableOverHttp()
    {
        var fixture = await StartAppAsync();
        await using WebApplication app = fixture.App;
        using HttpClient client = fixture.Client;
        var managedInstanceId = Guid.Parse("01981f71-0000-7000-8000-000000000019");
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/managed-event-instances/{managedInstanceId:D}/registration-challenges");
        request.Headers.Authorization = AuthenticationHeaderValue.Parse(HumanAuthorization);

        using HttpResponseMessage response = await client.SendAsync(request);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(response.Headers.CacheControl?.NoStore).IsTrue();
        await Assert.That(response.Headers.CacheControl?.NoCache).IsTrue();
        await Assert.That(response.Headers.Pragma.Select(value => value.Name))
            .Contains("no-cache");
        await Assert.That(fixture.Sender.Requests.Single())
            .IsTypeOf<IssueManagedInstanceRegistrationChallengeCommand>();
    }

    [Test]
    public async Task WebhookPortalSuccess_IsNotCacheableOverHttp()
    {
        var fixture = await StartAppAsync(portalSuccess: true);
        await using WebApplication app = fixture.App;
        using HttpClient client = fixture.Client;
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/portal-access");
        request.Headers.Authorization = AuthenticationHeaderValue.Parse(PartnerAuthorization);

        using HttpResponseMessage response = await client.SendAsync(request);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(response.Headers.CacheControl?.NoStore).IsTrue();
        await Assert.That(response.Headers.CacheControl?.NoCache).IsTrue();
        await Assert.That(response.Headers.Pragma.Select(value => value.Name))
            .Contains("no-cache");
    }

    private static StringContent Json(string value) =>
        new(value, Encoding.UTF8, "application/json");

    private static async Task AssertProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        string code,
        params string[] forbidden)
    {
        string body = await response.Content.ReadAsStringAsync();
        using JsonDocument problem = JsonDocument.Parse(body);

        await Assert.That(response.StatusCode).IsEqualTo(status);
        await Assert.That(response.Content.Headers.ContentType?.MediaType)
            .IsEqualTo("application/problem+json");
        await Assert.That(problem.RootElement.GetProperty("status").GetInt32())
            .IsEqualTo((int)status);
        await Assert.That(problem.RootElement.GetProperty("code").GetString())
            .IsEqualTo(code);
        await Assert.That(problem.RootElement.GetProperty("type").GetString())
            .IsEqualTo($"urn:event-control-plane:problem:{code}");
        await Assert.That(problem.RootElement.GetProperty("traceId").GetString()).IsNotEmpty();
        await Assert.That(problem.RootElement.GetProperty("timestamp").GetDateTimeOffset())
            .IsGreaterThan(DateTimeOffset.UnixEpoch);
        foreach (string value in forbidden)
        {
            await Assert.That(body).DoesNotContain(value, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static async Task<Wave3Fixture> StartAppAsync(bool portalSuccess = false)
    {
        ISender sender = DispatchProxy.Create<ISender, Wave3SenderProxy>();
        var recorder = (Wave3SenderProxy)sender;
        recorder.PortalSuccess = portalSuccess;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Development
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Host.UseSerilog((_, _, configuration) => configuration
            .MinimumLevel.Fatal()
            .WriteTo.Console());
        builder.Services.AddControlPlaneApiPlatform(builder.Configuration);
        builder.Services.AddPartnerBootstrapVisibility(true);
        builder.Services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = Wave3AuthenticationHandler.SchemeName;
                options.DefaultChallengeScheme = Wave3AuthenticationHandler.SchemeName;
            })
            .AddScheme<AuthenticationSchemeOptions, Wave3AuthenticationHandler>(
                Wave3AuthenticationHandler.SchemeName,
                _ => { });
        var authorization = builder.Services.AddAuthorizationBuilder();
        authorization.AddPolicy(
            ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy,
            policy =>
            {
                policy.AddAuthenticationSchemes(Wave3AuthenticationHandler.SchemeName);
                policy.RequireAuthenticatedUser();
                policy.RequireClaim("scope", "control-plane.operator");
            });
        authorization.AddPolicy(
            ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy,
            policy =>
            {
                policy.AddAuthenticationSchemes(Wave3AuthenticationHandler.SchemeName);
                policy.RequireAuthenticatedUser();
                policy.RequireClaim("scope", "control-plane.onboarding.create");
            });
        builder.Services.AddSingleton(sender);
        builder.Services.AddSingleton<ICurrentActor, Task11CurrentActor>();
        builder.Services.AddSingleton<ICerbosDecisionClient>(
            new Task11RecordingDecisionClient(Task11DecisionMode.Allow));
        builder.Services.AddSingleton<IRegistrationChallengeRepository>(
            new Wave3ChallengeRepository());
        builder.Services.AddSingleton<IClock>(new Wave3Clock());
        builder.Services.AddControllers()
            .AddApplicationPart(typeof(ControlPlaneApiPlatformExtensions).Assembly);

        WebApplication app = builder.Build();
        app.UseControlPlaneApiPlatform();
        app.MapControllers();
        await app.StartAsync();
        return new Wave3Fixture(
            app,
            new HttpClient { BaseAddress = new Uri(app.Urls.Single()) },
            recorder);
    }

    private sealed record Wave3Fixture(
        WebApplication App,
        HttpClient Client,
        Wave3SenderProxy Sender);

    private sealed class Wave3ChallengeRepository : IRegistrationChallengeRepository
    {
        public Task<RegistrationChallenge?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<RegistrationChallenge?>(null);

        public Task<RegistrationChallenge?> GetActiveByInstanceIdAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken) =>
            Task.FromResult<RegistrationChallenge?>(null);

        public Task AddAsync(RegistrationChallenge challenge, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class Wave3Clock : IClock
    {
        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    }
}

public class Wave3SenderProxy : DispatchProxy
{
    private static readonly byte[][] EvidenceLines =
    [
        Encoding.UTF8.GetBytes("{\"recordType\":\"audit\"}\n"),
        Encoding.UTF8.GetBytes("{\"recordType\":\"commercial-attribution\"}\n")
    ];

    public const string ProviderCanary = "wave3-task18-svix-provider-key-canary";

    public List<object> Requests { get; } = [];
    public string LastRequestText { get; private set; } = string.Empty;
    public bool PortalSuccess { get; set; }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        object request = args?[0]
            ?? throw new NotSupportedException(targetMethod?.Name);
        Requests.Add(request);
        LastRequestText = request.ToString() ?? string.Empty;
        return request switch
        {
            ExportOperationalEvidenceQuery => Task.FromResult(
                CommandResult<OperationalEvidenceExportView>.Succeeded(new(
                    EvidenceLines,
                    EvidenceLines.Length,
                    EvidenceLines.Sum(line => line.Length),
                    true))),
            RotateCoolifyCredentialCommand => Task.FromResult(
                CommandResult<InfrastructureConnectionView>.Failed(new ApplicationError(
                    "coolify_provider_unavailable",
                    ApplicationErrorCategory.Dependency,
                    "The infrastructure provider is temporarily unavailable."))),
            UpdateCustomerAccountCommand => Task.FromResult(
                CommandResult<CustomerAccountView>.Failed(new ApplicationError(
                    "customer_revision_mismatch",
                    ApplicationErrorCategory.Conflict,
                    "The customer changed; reload before retrying."))),
            ProvisionApprovedRevisionCommand => Task.FromResult(
                CommandResult<ProvisioningOperationView>.Failed(new ApplicationError(
                    "idempotency_key_conflict",
                    ApplicationErrorCategory.Conflict,
                    "The idempotency key was already used for different input."))),
            CreateWebhookPortalAccessCommand => PortalAccess(),
            IssueManagedInstanceRegistrationChallengeCommand command => Task.FromResult(
                CommandResult<ManagedInstanceRegistrationChallengeView>.Succeeded(new(
                    command.ManagedEventInstanceId,
                    "registration-challenge-token",
                    DateTimeOffset.UtcNow.AddMinutes(15)))),
            _ => throw new NotSupportedException(request.GetType().FullName)
        };
    }

    private Task<CommandResult<WebhookPortalAccessView>> PortalAccess() =>
        Task.FromResult(PortalSuccess
            ? CommandResult<WebhookPortalAccessView>.Succeeded(new(
                new Uri("https://portal.example.test/session"),
                DateTimeOffset.UtcNow.AddMinutes(15)))
            : CommandResult<WebhookPortalAccessView>.Failed(new ApplicationError(
                "svix_unavailable",
                ApplicationErrorCategory.Dependency,
                "Webhook portal access is temporarily unavailable.")));
}

public sealed class Wave3AuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Wave3";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string authorization = Request.Headers.Authorization.ToString();
        if (!authorization.StartsWith($"{SchemeName} ", StringComparison.Ordinal))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        string mode = authorization[(SchemeName.Length + 1)..];
        var claims = new List<Claim> { new("sub", $"wave3-{mode}") };
        if (mode == "human")
        {
            claims.Add(new Claim("scope", "control-plane.operator"));
        }
        else if (mode == "partner")
        {
            claims.Add(new Claim("scope", "control-plane.onboarding.create"));
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(principal, SchemeName)));
    }
}
