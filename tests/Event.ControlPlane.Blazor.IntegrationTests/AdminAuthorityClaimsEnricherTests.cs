// ABOUTME: Exercises server-verified administrator claim replacement at the confidential OIDC boundary.
// ABOUTME: Proves forged or stale local authority fails closed on missing, invalid, or failed API responses.

using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Event.ControlPlane.Blazor.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Event.ControlPlane.Blazor.IntegrationTests;

public sealed class AdminAuthorityClaimsEnricherTests
{
    [Test]
    public async Task EnrichAsync_ReplacesAllAdminClaimsFromVerifiedResponseOnly()
    {
        var tenantId = Guid.NewGuid();
        var organizationId = Guid.NewGuid();
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new
            {
                isInstanceAdmin = true,
                adminTenantIds = new[] { tenantId },
                adminOrganizationIds = new[] { organizationId }
            })
        });
        var enricher = CreateEnricher(handler);
        var principal = PrincipalWithForgedAdminClaims();
        var properties = TokenProperties("verified-access-token");

        var enriched = await enricher.EnrichAsync(principal, properties, CancellationToken.None);

        await Assert.That(enriched).IsTrue();
        await Assert.That(handler.Authorization).IsEqualTo("Bearer verified-access-token");
        await Assert.That(principal.FindAll("explore:admin:instance").Select(claim => claim.Value))
            .IsEquivalentTo(["true"]);
        await Assert.That(principal.FindAll("explore:admin:tenant").Select(claim => claim.Value))
            .IsEquivalentTo([tenantId.ToString()]);
        await Assert.That(principal.FindAll("explore:admin:organization").Select(claim => claim.Value))
            .IsEquivalentTo([organizationId.ToString()]);
        await Assert.That(principal.HasClaim("profile", "retained")).IsTrue();
        await Assert.That(principal.HasClaim("explore:admin:forged", "true")).IsFalse();
    }

    [Test]
    public async Task EnrichAsync_MissingTokenRemovesEveryAdminClaim()
    {
        var principal = PrincipalWithForgedAdminClaims();
        var enricher = CreateEnricher(new StubHandler(_ => throw new InvalidOperationException()));

        var enriched = await enricher.EnrichAsync(
            principal,
            new AuthenticationProperties(),
            CancellationToken.None);

        await Assert.That(enriched).IsFalse();
        await Assert.That(principal.Claims.Any(claim => claim.Type.StartsWith("explore:admin:"))).IsFalse();
    }

    [Test]
    public async Task EnrichAsync_MissingTokenStripsMixedCaseAdminClaimsBeforePolicyEvaluation()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthorization(options => options.AddPolicy(
            "instance-admin",
            policy => policy.RequireClaim(ControlPlaneAuthenticationDefaults.InstanceAdminClaim, "true")));
        await using ServiceProvider provider = services.BuildServiceProvider();
        var authorization = provider.GetRequiredService<IAuthorizationService>();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("sub", "operator"),
            new Claim("Explore:Admin:Instance", "true"),
            new Claim("Explore:Admin:Tenant", Guid.NewGuid().ToString()),
            new Claim("Explore:Admin:Organization", Guid.NewGuid().ToString())
        ], "test"));
        var enricher = CreateEnricher(new StubHandler(_ => throw new InvalidOperationException()));

        AuthorizationResult forged = await authorization.AuthorizeAsync(
            principal,
            resource: null,
            "instance-admin");
        bool enriched = await enricher.EnrichAsync(
            principal,
            new AuthenticationProperties(),
            CancellationToken.None);
        AuthorizationResult stripped = await authorization.AuthorizeAsync(
            principal,
            resource: null,
            "instance-admin");

        await Assert.That(forged.Succeeded).IsTrue();
        await Assert.That(enriched).IsFalse();
        await Assert.That(stripped.Succeeded).IsFalse();
        await Assert.That(principal.Claims.Any(claim => claim.Type.StartsWith(
            "explore:admin:",
            StringComparison.OrdinalIgnoreCase))).IsFalse();
    }

    [Arguments(HttpStatusCode.BadGateway, "{}")]
    [Arguments(HttpStatusCode.OK, "not-json-provider-body")]
    [Arguments(HttpStatusCode.OK, "{\"isInstanceAdmin\":true,\"adminTenantIds\":null,\"adminOrganizationIds\":null}")]
    [Test]
    public async Task EnrichAsync_FailedOrMalformedLookupLeavesNoAdminAuthority(
        HttpStatusCode status,
        string body)
    {
        var principal = PrincipalWithForgedAdminClaims();
        var handler = new StubHandler(_ => new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        });
        var enricher = CreateEnricher(handler);

        var enriched = await enricher.EnrichAsync(
            principal,
            TokenProperties("secret-not-for-logs"),
            CancellationToken.None);

        await Assert.That(enriched).IsFalse();
        await Assert.That(principal.Claims.Any(claim => claim.Type.StartsWith("explore:admin:"))).IsFalse();
    }

    [Test]
    public async Task EnrichAsync_TimeoutLeavesNoAdminAuthority()
    {
        var principal = PrincipalWithForgedAdminClaims();
        var enricher = CreateEnricher(new StubHandler(_ => throw new TaskCanceledException("timeout")));

        var enriched = await enricher.EnrichAsync(
            principal,
            TokenProperties("secret-not-for-logs"),
            CancellationToken.None);

        await Assert.That(enriched).IsFalse();
        await Assert.That(principal.Claims.Any(claim => claim.Type.StartsWith("explore:admin:"))).IsFalse();
    }

    [Arguments("text/plain", "{\"isInstanceAdmin\":true,\"adminTenantIds\":[],\"adminOrganizationIds\":[]}")]
    [Arguments("application/json", "{\"isInstanceAdmin\":true,\"adminTenantIds\":[],\"adminOrganizationIds\":[],\"unexpected\":true}")]
    [Arguments("application/json", "{\"isInstanceAdmin\":false,\"isInstanceAdmin\":true,\"adminTenantIds\":[],\"adminOrganizationIds\":[]}")]
    [Arguments("application/json", "{\"isInstanceAdmin\":true,\"adminOrganizationIds\":[]}")]
    [Arguments("application/json", "{\"isInstanceAdmin\":true,\"adminTenantIds\":null,\"adminOrganizationIds\":[]}")]
    [Test]
    public async Task EnrichAsync_RejectsNonJsonOrNonCanonicalAuthorityDocuments(
        string mediaType,
        string body)
    {
        var principal = PrincipalWithForgedAdminClaims();
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, mediaType)
        });
        var enricher = CreateEnricher(handler);

        bool enriched = await enricher.EnrichAsync(
            principal,
            TokenProperties("secret-not-for-logs"),
            CancellationToken.None);

        await Assert.That(enriched).IsFalse();
        await Assert.That(principal.Claims.Any(claim => claim.Type.StartsWith(
            "explore:admin:",
            StringComparison.OrdinalIgnoreCase))).IsFalse();
    }

    [Arguments(false)]
    [Arguments(true)]
    [Test]
    public async Task EnrichAsync_RejectsAuthorityDocumentsLargerThan32KiB(bool chunked)
    {
        string body = "{\"isInstanceAdmin\":true,\"adminTenantIds\":[],"
            + "\"adminOrganizationIds\":[],\"padding\":\""
            + new string('x', 33 * 1024)
            + "\"}";
        HttpContent content = chunked
            ? new ChunkedContent(body)
            : new StringContent(body, Encoding.UTF8, "application/json");
        var principal = PrincipalWithForgedAdminClaims();
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = content
        });
        var enricher = CreateEnricher(handler);

        bool enriched = await enricher.EnrichAsync(
            principal,
            TokenProperties("secret-not-for-logs"),
            CancellationToken.None);

        await Assert.That(enriched).IsFalse();
    }

    [Test]
    public async Task EnrichAsync_PropagatesCallerCancellation()
    {
        var principal = PrincipalWithForgedAdminClaims();
        var enricher = CreateEnricher(new CancellationAwareHandler());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        async Task InvokeAsync() => _ = await enricher.EnrichAsync(
            principal,
            TokenProperties("secret-not-for-logs"),
            cancellation.Token);

        await Assert.That(InvokeAsync).Throws<OperationCanceledException>();
    }

    [Test]
    public async Task EnrichAsync_DoesNotLogBearerOrResponseBody()
    {
        const string bearerCanary = "authority-bearer-canary-must-not-log";
        const string bodyCanary = "authority-body-canary-must-not-log";
        var logger = new CollectingLogger<AdminAuthorityClaimsEnricher>();
        using var client = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                $"{{\"unexpected\":\"{bodyCanary}\"}}",
                Encoding.UTF8,
                "application/json")
        }))
        {
            BaseAddress = new Uri("https://api.test/")
        };
        var enricher = new AdminAuthorityClaimsEnricher(
            new StubHttpClientFactory(client),
            logger);

        bool enriched = await enricher.EnrichAsync(
            PrincipalWithForgedAdminClaims(),
            TokenProperties(bearerCanary),
            CancellationToken.None);

        await Assert.That(enriched).IsFalse();
        await Assert.That(logger.Messages.Any(message => message.Contains(
            bearerCanary,
            StringComparison.Ordinal))).IsFalse();
        await Assert.That(logger.Messages.Any(message => message.Contains(
            bodyCanary,
            StringComparison.Ordinal))).IsFalse();
    }

    private static AdminAuthorityClaimsEnricher CreateEnricher(HttpMessageHandler handler)
    {
        var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.test/") };
        return new AdminAuthorityClaimsEnricher(
            new StubHttpClientFactory(client),
            NullLogger<AdminAuthorityClaimsEnricher>.Instance);
    }

    private static AuthenticationProperties TokenProperties(string accessToken)
    {
        var properties = new AuthenticationProperties();
        properties.StoreTokens([new AuthenticationToken { Name = "access_token", Value = accessToken }]);
        return properties;
    }

    private static ClaimsPrincipal PrincipalWithForgedAdminClaims() =>
        new(new ClaimsIdentity(
        [
            new Claim("sub", "operator"),
            new Claim("profile", "retained"),
            new Claim("explore:admin:instance", "true"),
            new Claim("explore:admin:tenant", Guid.NewGuid().ToString()),
            new Claim("explore:admin:organization", Guid.NewGuid().ToString()),
            new Claim("explore:admin:forged", "true")
        ], "test"));

    private sealed class StubHttpClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> send) : HttpMessageHandler
    {
        public string? Authorization { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Authorization = request.Headers.Authorization?.ToString();
            return Task.FromResult(send(request));
        }
    }

    private sealed class CancellationAwareHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("Unreachable after caller cancellation.");
        }
    }

    private sealed class ChunkedContent(string body) : HttpContent
    {
        private readonly byte[] _body = Encoding.UTF8.GetBytes(body);

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            stream.WriteAsync(_body).AsTask();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    private sealed class CollectingLogger<T> : ILogger<T>
    {
        private readonly List<string> _messages = [];

        internal IReadOnlyList<string> Messages => _messages;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) => _messages.Add(formatter(state, exception));
    }
}
