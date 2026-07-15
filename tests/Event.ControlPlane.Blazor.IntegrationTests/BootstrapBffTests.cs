// ABOUTME: Proves bootstrap credentials remain inside the protected opaque BFF session.
// ABOUTME: Covers subject binding, strict expiry, server-only claim forwarding, and cleanup.

using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Event.ControlPlane.Blazor.Authentication;
using Event.ControlPlane.Blazor.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Event.ControlPlane.Blazor.IntegrationTests;

public sealed class BootstrapBffTests
{
    private const string Subject = "keycloak-operator-subject";
    private const string Proof = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    [Test]
    public async Task BootstrapBffEndpoints_ArePostOnlyAuthenticatedAndAntiforgeryProtected()
    {
        await using var factory = new ControlPlaneApplicationFactory(authenticated: true);
        var endpoints = factory.Services.GetServices<EndpointDataSource>()
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText is
                "/auth/bootstrap/proof" or "/auth/bootstrap/owner")
            .ToArray();

        await Assert.That(endpoints.Length).IsEqualTo(2);
        foreach (var endpoint in endpoints)
        {
            await Assert.That(endpoint.Metadata.GetRequiredMetadata<IHttpMethodMetadata>().HttpMethods)
                .IsEquivalentTo([HttpMethods.Post]);
            await Assert.That(endpoint.Metadata.GetMetadata<IAuthorizeData>()).IsNotNull();
            await Assert.That(endpoint.Metadata.GetRequiredMetadata<IAntiforgeryMetadata>().RequiresValidation)
                .IsTrue();
        }
    }

    [Test]
    public async Task ProtectedTicketStore_BindsBootstrapProofAndRemovesItAtExpiry()
    {
        var now = new DateTimeOffset(2026, 7, 14, 18, 0, 0, TimeSpan.Zero);
        var timeProvider = new ManualTimeProvider(now);
        var directory = NewDirectory();
        var store = NewStore(directory, timeProvider);
        var key = await store.StoreAsync(Ticket(Subject), CancellationToken.None);

        var stored = await store.StoreBootstrapProofAsync(
            key,
            Subject,
            Proof,
            now.AddMinutes(10),
            CancellationToken.None);
        var available = await store.GetBootstrapProofAsync(
            key,
            Subject,
            CancellationToken.None);
        var wrongSubject = await store.GetBootstrapProofAsync(
            key,
            "different-subject",
            CancellationToken.None);

        await Assert.That(stored).IsTrue();
        await Assert.That(available).IsEqualTo(Proof);
        await Assert.That(wrongSubject).IsNull();
        await Assert.That(PersistedBytes(directory).AsSpan().IndexOf(Encoding.UTF8.GetBytes(Proof))).IsEqualTo(-1);

        var refreshed = await store.RetrieveAsync(key, CancellationToken.None);
        refreshed!.Properties.StoreTokens(
        [
            new AuthenticationToken { Name = "access_token", Value = "rotated-server-access-token" },
            new AuthenticationToken { Name = "expires_at", Value = DateTimeOffset.UtcNow.AddHours(1).ToString("O") }
        ]);
        await store.RenewAsync(key, refreshed, CancellationToken.None);
        await Assert.That(await store.GetBootstrapProofAsync(key, Subject, CancellationToken.None))
            .IsEqualTo(Proof);

        timeProvider.Advance(TimeSpan.FromMinutes(10));
        await Assert.That(await store.GetBootstrapProofAsync(key, Subject, CancellationToken.None)).IsNull();
        var ticket = await store.RetrieveAsync(key, CancellationToken.None);
        await Assert.That(ticket).IsNotNull();
        await Assert.That(ticket!.Properties.Items.Keys.Any(keyName => keyName.Contains("bootstrap", StringComparison.Ordinal))).IsFalse();
    }

    [Test]
    public async Task BootstrapBffService_IssuesAndClaimsWithoutReturningProof()
    {
        var now = new DateTimeOffset(2026, 7, 14, 18, 0, 0, TimeSpan.Zero);
        var directory = NewDirectory();
        var store = NewStore(directory, new ManualTimeProvider(now));
        var key = await store.StoreAsync(Ticket(Subject), CancellationToken.None);
        var handler = new BootstrapApiHandler(now);
        var service = new BootstrapBffService(new HttpClient(handler)
        {
            BaseAddress = new Uri("https://api.test/")
        }, store);

        var issued = await service.IssueProofAsync(
            key,
            Subject,
            "deployment-secret".AsMemory(),
            CancellationToken.None);
        var claimed = await service.ClaimFirstOwnerAsync(
            key,
            Subject,
            CancellationToken.None);

        await Assert.That(issued).IsEqualTo(BootstrapBffStatus.Succeeded);
        await Assert.That(claimed).IsEqualTo(BootstrapBffStatus.Succeeded);
        await Assert.That(handler.IssueBody).Contains("deployment-secret");
        await Assert.That(handler.ClaimBody).Contains(Proof);
        await Assert.That(await store.GetBootstrapProofAsync(key, Subject, CancellationToken.None)).IsNull();
        await Assert.That(PersistedBytes(directory).AsSpan().IndexOf(Encoding.UTF8.GetBytes(Proof))).IsEqualTo(-1);
    }

    [Test]
    public async Task BootstrapBffService_RejectsOversizedChunkedProofResponse()
    {
        var now = new DateTimeOffset(2026, 7, 14, 18, 0, 0, TimeSpan.Zero);
        var directory = NewDirectory();
        var store = NewStore(directory, new ManualTimeProvider(now));
        var key = await store.StoreAsync(Ticket(Subject), CancellationToken.None);
        var handler = new BootstrapApiHandler(now) { OversizedIssueResponse = true };
        var service = new BootstrapBffService(new HttpClient(handler)
        {
            BaseAddress = new Uri("https://api.test/")
        }, store);

        var status = await service.IssueProofAsync(
            key,
            Subject,
            "deployment-secret".AsMemory(),
            CancellationToken.None);

        await Assert.That(status).IsEqualTo(BootstrapBffStatus.Unavailable);
        await Assert.That(await store.GetBootstrapProofAsync(key, Subject, CancellationToken.None)).IsNull();
    }

    [Test]
    public async Task ProtectedTicketStore_RemovingSessionClearsBootstrapState()
    {
        var now = new DateTimeOffset(2026, 7, 14, 18, 0, 0, TimeSpan.Zero);
        var directory = NewDirectory();
        var store = NewStore(directory, new ManualTimeProvider(now));
        var key = await store.StoreAsync(Ticket(Subject), CancellationToken.None);
        await store.StoreBootstrapProofAsync(
            key,
            Subject,
            Proof,
            now.AddMinutes(10),
            CancellationToken.None);

        await store.RemoveSessionAsync(key, CancellationToken.None);

        await Assert.That(await store.GetBootstrapProofAsync(key, Subject, CancellationToken.None)).IsNull();
        await Assert.That(Directory.GetFiles(directory.FullName, "*.ticket")).IsEmpty();
    }

    private static ProtectedTicketStore NewStore(DirectoryInfo directory, TimeProvider timeProvider)
    {
        var provider = DataProtectionProvider.Create(
            new DirectoryInfo(Path.Combine(directory.FullName, "keys")),
            configuration => configuration.SetApplicationName("bootstrap-bff-tests"));
        return new ProtectedTicketStore(
            provider,
            directory,
            NullLogger<ProtectedTicketStore>.Instance,
            timeProvider);
    }

    private static DirectoryInfo NewDirectory() => Directory.CreateDirectory(Path.Combine(
        Path.GetTempPath(),
        nameof(BootstrapBffTests),
        Guid.CreateVersion7().ToString("N")));

    private static byte[] PersistedBytes(DirectoryInfo directory) =>
        File.ReadAllBytes(Directory.GetFiles(directory.FullName, "*.ticket").Single());

    private static AuthenticationTicket Ticket(string subject)
    {
        var properties = new AuthenticationProperties
        {
            IssuedUtc = DateTimeOffset.UtcNow,
            ExpiresUtc = DateTimeOffset.UtcNow.AddHours(1)
        };
        properties.StoreTokens(
        [
            new AuthenticationToken { Name = "access_token", Value = "server-access-token" },
            new AuthenticationToken { Name = "expires_at", Value = DateTimeOffset.UtcNow.AddHours(1).ToString("O") }
        ]);
        return new AuthenticationTicket(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", subject)], "oidc")),
            properties,
            CookieAuthenticationDefaults.AuthenticationScheme);
    }

    private sealed class ManualTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;

        public void Advance(TimeSpan duration) => utcNow += duration;
    }

    private sealed class BootstrapApiHandler(DateTimeOffset now) : HttpMessageHandler
    {
        public string IssueBody { get; private set; } = string.Empty;
        public string ClaimBody { get; private set; } = string.Empty;
        public bool OversizedIssueResponse { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);
            if (request.RequestUri?.AbsolutePath == "/api/initialization/proof")
            {
                IssueBody = body;
                if (OversizedIssueResponse)
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StreamContent(new MemoryStream(new byte[4 * 1024 + 1]))
                    };
                }

                return Json(HttpStatusCode.OK, new { proof = Proof, expiresAt = now.AddMinutes(10) });
            }

            ClaimBody = body;
            return Json(HttpStatusCode.OK, new
            {
                operatorAccountId = Guid.CreateVersion7(),
                alreadyClaimed = false
            });
        }

        private static HttpResponseMessage Json(HttpStatusCode status, object value) => new(status)
        {
            Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json")
        };
    }
}
