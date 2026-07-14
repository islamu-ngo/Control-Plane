// ABOUTME: Verifies Coolify validation, request-scoped credentials, rate limits, and redacted failures.
// ABOUTME: Exercises the real generated team contract behind an in-memory HTTP and credential boundary.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Infrastructure.Coolify;
using Microsoft.Extensions.Options;

namespace Event.ControlPlane.Infrastructure.IntegrationTests;

public sealed class CoolifyClientTests
{
    private const string Credential = "coolify-token-canary";
    private static readonly Uri Endpoint = new("https://coolify.example/");

    [Test]
    public async Task ValidateConnection_UsesNoAuthForHealthAndBearerForApprovedApiReads()
    {
        var transport = new CoolifyTransportHandler(SuccessResponse);
        var client = CreateClient(transport);

        var result = await ValidateAsync(client, "7");

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value!.ProviderVersion).IsEqualTo("4.0.0");
        await Assert.That(result.Value.SupportedValues).Contains(CoolifyCapabilityNames.VersionRead);
        await Assert.That(result.Value.SupportedValues).Contains(CoolifyCapabilityNames.TeamRead);
        await Assert.That(result.Value.SupportedValues).DoesNotContain(CoolifyCapabilityNames.ServicesRedeploy);
        await Assert.That(transport.Requests.Count).IsEqualTo(3);
        await Assert.That(transport.Requests[0].Path).IsEqualTo("/api/health");
        await Assert.That(transport.Requests[0].Authorization).IsNull();
        await Assert.That(transport.Requests[1].Path).IsEqualTo("/api/v1/version");
        await Assert.That(transport.Requests[1].Authorization).IsEqualTo($"Bearer {Credential}");
        await Assert.That(transport.Requests[2].Path).IsEqualTo("/api/v1/teams/current");
        await Assert.That(transport.Requests[2].Authorization).IsEqualTo($"Bearer {Credential}");
    }

    [Test]
    public async Task ValidateConnection_RetriesOneReadForBoundedRetryAfter()
    {
        var versionAttempts = 0;
        var transport = new CoolifyTransportHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath == "/api/v1/version" && versionAttempts++ == 0)
            {
                var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero);
                return response;
            }

            return SuccessResponse(request);
        });
        var client = CreateClient(transport);

        var result = await ValidateAsync(client, "7");

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(versionAttempts).IsEqualTo(2);
        await Assert.That(transport.Requests.Count).IsEqualTo(4);
    }

    [Test]
    public async Task ValidateConnection_NormalizesProviderFailureWithoutResponseBody()
    {
        const string responseCanary = "provider-response-secret-canary";
        var transport = new CoolifyTransportHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath == "/api/v1/teams/current")
            {
                return JsonResponse(
                    HttpStatusCode.Unauthorized,
                    "{\"message\":\"" + responseCanary + "\"}");
            }

            return SuccessResponse(request);
        });
        var client = CreateClient(transport);

        var result = await ValidateAsync(client, "7");

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("coolify_authentication_failed");
        await Assert.That(result.Error.RedactedMessage).DoesNotContain(responseCanary);
        await Assert.That(result.Error.RedactedMessage).DoesNotContain(Credential);
    }

    [Test]
    public async Task AuthenticationHandler_BlocksCrossOriginWithoutForwardingAuthorization()
    {
        var transport = new CoolifyTransportHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var credentialStore = new StubCredentialStore(Credential);
        using var invoker = new HttpMessageInvoker(new CoolifyAuthenticationHandler(credentialStore)
        {
            InnerHandler = transport
        });
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://other.example/api/v1/version");
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", "caller-controlled");
        request.Options.Set(
            CoolifyRequestContext.Key,
            new CoolifyRequestContext(new ConnectorCredentialReference("credential-ref"), Endpoint));

        await Assert.That(async () => await invoker.SendAsync(request, CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(request.Headers.Authorization).IsNull();
        await Assert.That(transport.Requests).IsEmpty();
    }

    [Test]
    public async Task ValidateConnection_RejectsRemoteHttpBeforeTransport()
    {
        var transport = new CoolifyTransportHandler(SuccessResponse);
        var client = CreateClient(transport, allowInsecureLocalHttp: true);

        var result = await ValidateAsync(
            client,
            "7",
            new Uri("http://coolify.example/"));

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("coolify_endpoint_invalid");
        await Assert.That(transport.Requests).IsEmpty();
    }

    [Test]
    public async Task ListServers_ProjectsOnlySafeReachabilityFields()
    {
        const string providerSecret = "sentinel-secret-canary";
        var transport = new CoolifyTransportHandler(request =>
            request.RequestUri!.AbsolutePath == "/api/v1/servers"
                ? JsonResponse(
                    HttpStatusCode.OK,
                    "[{\"id\":3,\"uuid\":\"server-opaque\",\"name\":\"Primary\","
                    + "\"validation_logs\":\"private-log\",\"settings\":{\"is_reachable\":true,"
                    + "\"is_usable\":false,\"sentinel_token\":\"" + providerSecret + "\"}}]")
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        var client = CreateClient(transport);

        var result = await client.ListServersAsync(
            Endpoint,
            new ConnectorCredentialReference("credential-ref"),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value!.Count).IsEqualTo(1);
        await Assert.That(result.Value[0].Id).IsEqualTo(3);
        await Assert.That(result.Value[0].Uuid).IsEqualTo("server-opaque");
        await Assert.That(result.Value[0].IsReachable).IsTrue();
        await Assert.That(result.Value[0].IsUsable).IsFalse();
        await Assert.That(result.Value[0].ToString()).DoesNotContain(providerSecret);
        await Assert.That(transport.Requests.Single().Authorization)
            .IsEqualTo($"Bearer {Credential}");
    }

    [Test]
    public async Task ListProjects_RejectsMissingProviderIdentity()
    {
        var transport = new CoolifyTransportHandler(request =>
            request.RequestUri!.AbsolutePath == "/api/v1/projects"
                ? JsonResponse(HttpStatusCode.OK, "[{\"id\":1,\"name\":\"Missing UUID\"}]")
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        var client = CreateClient(transport);

        var result = await client.ListProjectsAsync(
            Endpoint,
            new ConnectorCredentialReference("credential-ref"),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("coolify_invalid_response");
    }

    [Test]
    public async Task ListEnvironments_MapsOfficialRuntimeUuidWithoutProjectId()
    {
        var transport = new CoolifyTransportHandler(request =>
            request.RequestUri!.AbsolutePath == "/api/v1/projects/project-uuid/environments"
                ? JsonResponse(
                    HttpStatusCode.OK,
                    "[{\"id\":20,\"uuid\":\"environment-uuid\",\"name\":\"production\"}]")
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        var client = CreateClient(transport);

        var result = await client.ListEnvironmentsAsync(
            Endpoint,
            "project-uuid",
            new ConnectorCredentialReference("credential-ref"),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value!.Single())
            .IsEqualTo(new CoolifyEnvironmentSummary(
                20,
                "environment-uuid",
                "project-uuid",
                "production"));
    }

    [Test]
    public async Task RedeployService_UsesLatestImagesAndNeverBlindlyRetriesTheMutation()
    {
        var transport = new CoolifyTransportHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        var client = CreateClient(transport);

        var result = await client.RedeployServiceAsync(
            Endpoint,
            "service-uuid",
            new ConnectorCredentialReference("credential-ref"),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("coolify_rate_limited");
        await Assert.That(transport.Requests).HasSingleItem();
        await Assert.That(transport.Requests[0].Method).IsEqualTo(HttpMethod.Post.Method);
        await Assert.That(transport.Requests[0].Path)
            .IsEqualTo("/api/v1/services/service-uuid/restart");
        await Assert.That(transport.Requests[0].Query).IsEqualTo("?latest=true");
        await Assert.That(transport.Requests[0].Authorization)
            .IsEqualTo($"Bearer {Credential}");
    }

    [Test]
    public async Task RestartService_DoesNotPullLatestImagesOrBlindlyRetryTheMutation()
    {
        var transport = new CoolifyTransportHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        var client = CreateClient(transport);

        var result = await client.RestartServiceAsync(
            Endpoint,
            "service-uuid",
            new ConnectorCredentialReference("credential-ref"),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("coolify_rate_limited");
        await Assert.That(transport.Requests).HasSingleItem();
        await Assert.That(transport.Requests[0].Method).IsEqualTo(HttpMethod.Post.Method);
        await Assert.That(transport.Requests[0].Path)
            .IsEqualTo("/api/v1/services/service-uuid/restart");
        await Assert.That(transport.Requests[0].Query).IsEqualTo("?latest=false");
        await Assert.That(transport.Requests[0].Authorization)
            .IsEqualTo($"Bearer {Credential}");
    }

    [Test]
    public async Task ValidateConnection_IntersectsVerifiedCapabilitiesWithDeclaredPermissions()
    {
        var transport = new CoolifyTransportHandler(request =>
            request.RequestUri!.AbsolutePath == "/api/v1/version"
                ? TextResponse("v4.1.2", "text/html")
                : SuccessResponse(request));
        var client = CreateClient(transport);

        var result = await ValidateAsync(client, "7");
        var readOnly = result.Value!.EffectiveFor([CoolifyTokenPermission.Read]);
        var sensitiveRead = result.Value.EffectiveFor(
            [CoolifyTokenPermission.Read, CoolifyTokenPermission.ReadSensitive]);
        var deploy = result.Value.EffectiveFor(
            [CoolifyTokenPermission.Read, CoolifyTokenPermission.Deploy]);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value.ProviderVersion).IsEqualTo("4.1.2");
        await Assert.That(readOnly).DoesNotContain(CoolifyCapabilityNames.ServicesSensitiveRead);
        await Assert.That(sensitiveRead).Contains(CoolifyCapabilityNames.ServicesSensitiveRead);
        await Assert.That(readOnly).DoesNotContain(CoolifyCapabilityNames.ServicesRedeploy);
        await Assert.That(deploy).Contains(CoolifyCapabilityNames.ServicesRestart);
        await Assert.That(deploy).Contains(CoolifyCapabilityNames.ServicesRedeploy);
    }

    private static CoolifyClient CreateClient(
        CoolifyTransportHandler transport,
        bool allowInsecureLocalHttp = false)
    {
        var settings = Options.Create(new CoolifyOptions
        {
            AllowInsecureLocalHttp = allowInsecureLocalHttp,
            RequestTimeout = TimeSpan.FromSeconds(2),
            MaximumRateLimitDelay = TimeSpan.FromMilliseconds(10),
            MaximumResponseBytes = 8_192
        });
        var handler = new CoolifyResponseLimitHandler(settings)
        {
            InnerHandler = new CoolifyAuthenticationHandler(new StubCredentialStore(Credential))
            {
                InnerHandler = transport
            }
        };
        return new CoolifyClient(
            new StubHttpClientFactory(() => new HttpClient(handler, disposeHandler: false)),
            settings,
            new FixedClock(new DateTimeOffset(2026, 7, 11, 12, 0, 0, TimeSpan.Zero)));
    }

    private static Task<CommandResult<CoolifyConnectionCapabilities>> ValidateAsync(
        CoolifyClient client,
        string teamReference,
        Uri? endpoint = null) =>
        client.ValidateConnectionAsync(
            endpoint ?? Endpoint,
            teamReference,
            new ConnectorCredentialReference("credential-ref"),
            CancellationToken.None);

    private static HttpResponseMessage SuccessResponse(HttpRequestMessage request) =>
        request.RequestUri!.AbsolutePath switch
        {
            "/api/health" => TextResponse("OK", "text/plain"),
            "/api/v1/version" => TextResponse("v4.0.0", "text/html"),
            "/api/v1/teams/current" => JsonResponse(HttpStatusCode.OK, "{\"id\":7,\"name\":\"Partner\"}"),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound)
        };

    private static HttpResponseMessage TextResponse(string value, string mediaType) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(value, Encoding.UTF8, mediaType)
        };

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, string value) =>
        new(status)
        {
            Content = new StringContent(value, Encoding.UTF8, "application/json")
        };

    private sealed class StubHttpClientFactory(Func<HttpClient> createClient) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => createClient();
    }

    private sealed class CoolifyTransportHandler(
        Func<HttpRequestMessage, HttpResponseMessage> responseFactory) : HttpMessageHandler
    {
        public List<CapturedRequest> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests.Add(new CapturedRequest(
                request.Method.Method,
                request.RequestUri!.AbsolutePath,
                request.RequestUri.Query,
                request.Headers.Authorization?.ToString()));
            return Task.FromResult(responseFactory(request));
        }
    }

    private sealed record CapturedRequest(
        string Method,
        string Path,
        string Query,
        string? Authorization);

    private sealed class StubCredentialStore(string credential) : IConnectorCredentialStore
    {
        public Task<ConnectorCredentialReference> StoreAsync(
            ReadOnlyMemory<char> value,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<TResult> UseAsync<TResult>(
            ConnectorCredentialReference reference,
            UseCredentialAsync<TResult> useCredential,
            CancellationToken cancellationToken) =>
            useCredential(credential.AsMemory(), cancellationToken);

        public Task<ConnectorCredentialReference> RotateAsync(
            ConnectorCredentialReference reference,
            ReadOnlyMemory<char> replacement,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task RevokeAsync(
            ConnectorCredentialReference reference,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }
}
