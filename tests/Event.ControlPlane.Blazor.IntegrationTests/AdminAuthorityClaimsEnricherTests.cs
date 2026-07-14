// ABOUTME: Exercises server-verified administrator claim replacement at the confidential OIDC boundary.
// ABOUTME: Proves forged or stale local authority fails closed on missing, invalid, or failed API responses.

using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Event.ControlPlane.Blazor.Authentication;
using Microsoft.AspNetCore.Authentication;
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

    [Arguments(HttpStatusCode.BadGateway, "{}")]
    [Arguments(HttpStatusCode.OK, "not-json-provider-body")]
    [Test]
    public async Task EnrichAsync_FailedOrMalformedLookupLeavesNoAdminAuthority(
        HttpStatusCode status,
        string body)
    {
        var principal = PrincipalWithForgedAdminClaims();
        var handler = new StubHandler(_ => new HttpResponseMessage(status)
        {
            Content = new StringContent(body)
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
}
