// ABOUTME: Proves bounded, fail-closed administrator authority refresh for protected cookie tickets.
// ABOUTME: Exercises revoke, promote, token rotation, stale tickets, and concurrent validation fencing.

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Event.ControlPlane.Blazor.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Event.ControlPlane.Blazor.IntegrationTests;

public sealed class AdminAuthorityTicketValidatorTests
{
    [Test]
    public async Task OutageRevokesAuthorityAndPromotionAppearsAtTheExplicitBound()
    {
        var now = new ManualTimeProvider(new DateTimeOffset(2026, 7, 19, 10, 0, 0, TimeSpan.Zero));
        var authority = new MutableAuthorityHandler(HttpStatusCode.ServiceUnavailable, isInstanceAdmin: false);
        using var harness = new ValidationHarness(authority, now);
        AuthenticationTicket stale = await harness.StoreTicketAsync(hasInstanceAdmin: true);

        ClaimsPrincipal denied = await harness.Validator.ValidateAsync(
            stale,
            "authority-outage",
            CancellationToken.None);
        AuthenticationTicket persistedDenial = await harness.GetTicketAsync();
        authority.Set(HttpStatusCode.OK, true);

        now.Advance(AdminAuthorityTicketValidator.ValidationInterval - TimeSpan.FromMilliseconds(1));
        ClaimsPrincipal beforeBound = await harness.Validator.ValidateAsync(
            persistedDenial,
            "before-bound",
            CancellationToken.None);
        now.Advance(TimeSpan.FromMilliseconds(1));
        ClaimsPrincipal promoted = await harness.Validator.ValidateAsync(
            await harness.GetTicketAsync(),
            "at-bound",
            CancellationToken.None);

        await Assert.That(denied.HasClaim(
            ControlPlaneAuthenticationDefaults.InstanceAdminClaim,
            "true")).IsFalse();
        await Assert.That(beforeBound.HasClaim(
            ControlPlaneAuthenticationDefaults.InstanceAdminClaim,
            "true")).IsFalse();
        await Assert.That(promoted.HasClaim(
            ControlPlaneAuthenticationDefaults.InstanceAdminClaim,
            "true")).IsTrue();
        await Assert.That(authority.Requests).IsEqualTo(2);
    }

    [Test]
    public async Task ExpiredAccessTokenIsRotatedBeforeAuthorityLookupAndRemainsProtected()
    {
        const string rotatedAccessToken = "rotated-access-token-plaintext-canary";
        const string rotatedRefreshToken = "rotated-refresh-token-plaintext-canary";
        var now = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var authority = new MutableAuthorityHandler(HttpStatusCode.OK, isInstanceAdmin: true);
        var oidc = new OidcRefreshHandler(rotatedAccessToken, rotatedRefreshToken);
        using var harness = new ValidationHarness(authority, now, oidc);
        AuthenticationTicket stale = await harness.StoreTicketAsync(
            hasInstanceAdmin: false,
            accessToken: "expired-access-token-plaintext-canary",
            refreshToken: "refresh-token-plaintext-canary",
            accessTokenExpiresAt: DateTimeOffset.UtcNow.AddMinutes(-1));

        ClaimsPrincipal promoted = await harness.Validator.ValidateAsync(
            stale,
            "token-rotation",
            CancellationToken.None);
        byte[] persisted = await File.ReadAllBytesAsync(harness.TicketPath);

        await Assert.That(promoted.HasClaim(
            ControlPlaneAuthenticationDefaults.InstanceAdminClaim,
            "true")).IsTrue();
        await Assert.That(authority.Authorization).IsEqualTo($"Bearer {rotatedAccessToken}");
        await Assert.That(oidc.TokenRequests).IsEqualTo(1);
        await Assert.That(persisted.AsSpan().IndexOf(Encoding.UTF8.GetBytes(rotatedAccessToken)))
            .IsEqualTo(-1);
        await Assert.That(persisted.AsSpan().IndexOf(Encoding.UTF8.GetBytes(rotatedRefreshToken)))
            .IsEqualTo(-1);
    }

    [Test]
    public async Task ConcurrentStaleValidatorsUseOneLookupAndCannotRestoreOldPrivilege()
    {
        var now = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var authority = new BlockingAuthorityHandler();
        using var harness = new ValidationHarness(authority, now);
        AuthenticationTicket stale = await harness.StoreTicketAsync(hasInstanceAdmin: true);
        AuthenticationTicket staleCopy = Clone(stale);

        Task<ClaimsPrincipal> first = harness.Validator.ValidateAsync(
            stale,
            "first-validator",
            CancellationToken.None);
        await authority.RequestStarted.Task;
        Task<ClaimsPrincipal> second = harness.Validator.ValidateAsync(
            staleCopy,
            "second-validator",
            CancellationToken.None);
        authority.ReleaseResponse.SetResult();
        ClaimsPrincipal[] results = await Task.WhenAll(first, second);
        AuthenticationTicket persisted = await harness.GetTicketAsync();

        await Assert.That(authority.Requests).IsEqualTo(1);
        await Assert.That(results.All(principal => !principal.HasClaim(
            ControlPlaneAuthenticationDefaults.InstanceAdminClaim,
            "true"))).IsTrue();
        await Assert.That(persisted.Principal.HasClaim(
            ControlPlaneAuthenticationDefaults.InstanceAdminClaim,
            "true")).IsFalse();
    }

    [Test]
    public async Task ConcurrentExpiredPrivilegedTicketsUseOneRefreshAndOneDenyingLookup()
    {
        const string rotatedAccessToken = "concurrent-rotated-access-token-canary";
        const string rotatedRefreshToken = "concurrent-rotated-refresh-token-canary";
        var now = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var authority = new BlockingAuthorityHandler();
        var oidc = new OidcRefreshHandler(rotatedAccessToken, rotatedRefreshToken);
        using var harness = new ValidationHarness(authority, now, oidc);
        AuthenticationTicket stale = await harness.StoreTicketAsync(
            hasInstanceAdmin: true,
            accessToken: "concurrent-expired-access-token-canary",
            refreshToken: "concurrent-refresh-token-canary",
            accessTokenExpiresAt: DateTimeOffset.UtcNow.AddMinutes(-1));
        AuthenticationTicket staleCopy = Clone(stale);

        Task<ClaimsPrincipal> first = harness.Validator.ValidateAsync(
            stale,
            "first-expired-validator",
            CancellationToken.None);
        await authority.RequestStarted.Task;
        Task<ClaimsPrincipal> second = harness.Validator.ValidateAsync(
            staleCopy,
            "second-expired-validator",
            CancellationToken.None);
        authority.ReleaseResponse.SetResult();
        ClaimsPrincipal[] results = await Task.WhenAll(first, second);
        AuthenticationTicket persisted = await harness.GetTicketAsync();
        byte[] ciphertext = await File.ReadAllBytesAsync(harness.TicketPath);

        await Assert.That(oidc.TokenRequests).IsEqualTo(1);
        await Assert.That(authority.Requests).IsEqualTo(1);
        await Assert.That(results.All(principal => !principal.HasClaim(
            ControlPlaneAuthenticationDefaults.InstanceAdminClaim,
            "true"))).IsTrue();
        await Assert.That(persisted.Principal.HasClaim(
            ControlPlaneAuthenticationDefaults.InstanceAdminClaim,
            "true")).IsFalse();
        await Assert.That(ciphertext.AsSpan().IndexOf(Encoding.UTF8.GetBytes(rotatedAccessToken)))
            .IsEqualTo(-1);
        await Assert.That(ciphertext.AsSpan().IndexOf(Encoding.UTF8.GetBytes(rotatedRefreshToken)))
            .IsEqualTo(-1);
    }

    [Test]
    public async Task NewerPersistedDenialWinsOverAnOlderPrivilegedTicket()
    {
        var now = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var authority = new MutableAuthorityHandler(HttpStatusCode.OK, isInstanceAdmin: false);
        using var harness = new ValidationHarness(authority, now);
        AuthenticationTicket stalePrivileged = await harness.StoreTicketAsync(hasInstanceAdmin: true);
        _ = await harness.Validator.ValidateAsync(
            Clone(stalePrivileged),
            "revoke",
            CancellationToken.None);
        authority.Set(HttpStatusCode.OK, true);

        ClaimsPrincipal staleResult = await harness.Validator.ValidateAsync(
            stalePrivileged,
            "stale-completion",
            CancellationToken.None);

        await Assert.That(staleResult.HasClaim(
            ControlPlaneAuthenticationDefaults.InstanceAdminClaim,
            "true")).IsFalse();
        await Assert.That(authority.Requests).IsEqualTo(1);
    }

    [Test]
    public async Task BlockedLeaseFailsClosedWithinTheOverallValidationCeiling()
    {
        var now = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var authority = new MutableAuthorityHandler(HttpStatusCode.OK, isInstanceAdmin: true);
        using var harness = new ValidationHarness(
            authority,
            now,
            validationTimeout: TimeSpan.FromMilliseconds(50));
        AuthenticationTicket privileged = await harness.StoreTicketAsync(hasInstanceAdmin: true);
        await using var heldLease = await harness.Store.TryAcquireLeaseAsync(
            harness.SessionKey,
            TimeSpan.FromSeconds(1),
            CancellationToken.None)
            ?? throw new InvalidOperationException("The test could not hold the session lease.");

        ClaimsPrincipal denied = await harness.Validator.ValidateAsync(
                privileged,
                "blocked-lease",
                CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(1));

        await Assert.That(denied.HasClaim(
            ControlPlaneAuthenticationDefaults.InstanceAdminClaim,
            "true")).IsFalse();
        await Assert.That(authority.Requests).IsEqualTo(0);
    }

    [Test]
    public async Task UsableTokenRequiresFreshProviderAvailabilityAtTheAuthorityBound()
    {
        var now = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var authority = new MutableAuthorityHandler(HttpStatusCode.OK, isInstanceAdmin: true);
        var oidc = new MutableOidcAvailabilityHandler(HttpStatusCode.ServiceUnavailable);
        using var harness = new ValidationHarness(authority, now, oidc);
        AuthenticationTicket ticket = await harness.StoreTicketAsync(hasInstanceAdmin: true);
        string sessionKey = harness.SessionKey;
        await Assert.That(ticket.Principal.HasClaim(
            ControlPlaneAuthenticationDefaults.InstanceAdminClaim,
            "true")).IsTrue();

        ClaimsPrincipal denied = await harness.Validator.ValidateAsync(
            ticket,
            "provider-outage",
            CancellationToken.None);
        AuthenticationTicket persistedDenial = await harness.GetTicketAsync();
        await Assert.That(denied.HasClaim(
            ControlPlaneAuthenticationDefaults.InstanceAdminClaim,
            "true")).IsFalse();
        await Assert.That(persistedDenial.Principal.HasClaim(
            ControlPlaneAuthenticationDefaults.InstanceAdminClaim,
            "true")).IsFalse();
        await Assert.That(authority.Requests).IsEqualTo(0);
        oidc.StatusCode = HttpStatusCode.OK;

        now.Advance(AdminAuthorityTicketValidator.ValidationInterval - TimeSpan.FromMilliseconds(1));
        ClaimsPrincipal beforeBound = await harness.Validator.ValidateAsync(
            persistedDenial,
            "provider-before-bound",
            CancellationToken.None);
        now.Advance(TimeSpan.FromMilliseconds(1));
        ClaimsPrincipal promoted = await harness.Validator.ValidateAsync(
            await harness.GetTicketAsync(),
            "provider-at-bound",
            CancellationToken.None);

        await Assert.That(beforeBound.HasClaim(
            ControlPlaneAuthenticationDefaults.InstanceAdminClaim,
            "true")).IsFalse();
        await Assert.That(promoted.HasClaim(
            ControlPlaneAuthenticationDefaults.InstanceAdminClaim,
            "true")).IsTrue();
        await Assert.That(harness.SessionKey).IsEqualTo(sessionKey);
        await Assert.That(authority.Requests).IsEqualTo(1);
        await Assert.That(oidc.DiscoveryRequests).IsEqualTo(2);
    }

    private static AuthenticationTicket Clone(AuthenticationTicket ticket) =>
        TicketSerializer.Default.Deserialize(TicketSerializer.Default.Serialize(ticket))!;

    private sealed class ValidationHarness : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateDirectory(Path.Combine(
            Path.GetTempPath(),
            nameof(AdminAuthorityTicketValidatorTests),
            Guid.CreateVersion7().ToString("N")));
        private readonly HttpClient _authorityClient;
        private readonly HttpClient _oidcClient;
        private string? _key;

        internal ValidationHarness(
            HttpMessageHandler authorityHandler,
            TimeProvider timeProvider,
            HttpMessageHandler? oidcHandler = null,
            TimeSpan? validationTimeout = null)
        {
            var provider = DataProtectionProvider.Create(
                new DirectoryInfo(Path.Combine(_root.FullName, "keys")),
                options => options.SetApplicationName("authority-validator-tests"));
            Store = new ProtectedTicketStore(
                provider,
                new DirectoryInfo(Path.Combine(_root.FullName, "sessions")),
                NullLogger<ProtectedTicketStore>.Instance,
                timeProvider);
            _authorityClient = new HttpClient(authorityHandler)
            {
                BaseAddress = new Uri("https://api.test/")
            };
            _oidcClient = new HttpClient(
                oidcHandler ?? new MutableOidcAvailabilityHandler(HttpStatusCode.OK));
            var oidc = new BlazorOidcOptions
            {
                Authority = "https://identity.test/realms/ISLAMU-Control-Plane-Admin",
                ClientId = BlazorOidcOptions.CanonicalClientId,
                ClientSecret = "test-only-client-secret"
            };
            var tokens = new OidcSessionTokenService(
                Store,
                oidc,
                OidcAuthorityBoundary.Create(oidc.Authority, isDevelopment: false),
                new StubHttpClientFactory(_oidcClient),
                NullLogger<OidcSessionTokenService>.Instance);
            var enricher = new AdminAuthorityClaimsEnricher(
                new StubHttpClientFactory(_authorityClient),
                NullLogger<AdminAuthorityClaimsEnricher>.Instance);
            Validator = new AdminAuthorityTicketValidator(
                Store,
                tokens,
                enricher,
                timeProvider,
                NullLogger<AdminAuthorityTicketValidator>.Instance,
                validationTimeout ?? AdminAuthorityTicketValidator.ValidationTimeout);
        }

        internal ProtectedTicketStore Store { get; }
        internal AdminAuthorityTicketValidator Validator { get; }
        internal string SessionKey => _key
            ?? throw new InvalidOperationException("The protected ticket has not been stored.");

        internal string TicketPath
        {
            get
            {
                var id = Guid.ParseExact(_key!["session:".Length..], "N");
                return Path.Combine(_root.FullName, "sessions", $"session-{id:N}.ticket");
            }
        }

        internal async Task<AuthenticationTicket> StoreTicketAsync(
            bool hasInstanceAdmin,
            string accessToken = "usable-access-token",
            string refreshToken = "usable-refresh-token",
            DateTimeOffset? accessTokenExpiresAt = null)
        {
            var claims = new List<Claim> { new("sub", "operator") };
            if (hasInstanceAdmin)
            {
                claims.Add(new Claim(
                    ControlPlaneAuthenticationDefaults.InstanceAdminClaim,
                    "true"));
            }

            var properties = new AuthenticationProperties
            {
                IssuedUtc = DateTimeOffset.UtcNow,
                ExpiresUtc = DateTimeOffset.UtcNow.AddHours(1)
            };
            properties.StoreTokens(
            [
                new AuthenticationToken { Name = "access_token", Value = accessToken },
                new AuthenticationToken { Name = "refresh_token", Value = refreshToken },
                new AuthenticationToken
                {
                    Name = "expires_at",
                    Value = (accessTokenExpiresAt ?? DateTimeOffset.UtcNow.AddMinutes(10))
                        .ToString("O", CultureInfo.InvariantCulture)
                }
            ]);
            var ticket = new AuthenticationTicket(
                new ClaimsPrincipal(new ClaimsIdentity(claims, "oidc")),
                properties,
                CookieAuthenticationDefaults.AuthenticationScheme);
            _key = await Store.StoreAsync(ticket, CancellationToken.None);
            return await GetTicketAsync();
        }

        internal async Task<AuthenticationTicket> GetTicketAsync() =>
            await Store.RetrieveAsync(_key!, CancellationToken.None)
            ?? throw new InvalidOperationException("The protected ticket disappeared.");

        public void Dispose()
        {
            _authorityClient.Dispose();
            _oidcClient.Dispose();
            if (_root.Exists)
            {
                _root.Delete(recursive: true);
            }
        }
    }

    private sealed class StubHttpClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class MutableAuthorityHandler(
        HttpStatusCode statusCode,
        bool isInstanceAdmin) : HttpMessageHandler
    {
        private HttpStatusCode _statusCode = statusCode;
        private bool _isInstanceAdmin = isInstanceAdmin;
        private int _requests;

        internal int Requests => Volatile.Read(ref _requests);
        internal string? Authorization { get; private set; }

        internal void Set(HttpStatusCode status, bool isInstanceAdminValue)
        {
            _statusCode = status;
            _isInstanceAdmin = isInstanceAdminValue;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _requests);
            Authorization = request.Headers.Authorization?.ToString();
            var response = new HttpResponseMessage(_statusCode);
            if (_statusCode == HttpStatusCode.OK)
            {
                response.Content = JsonContent.Create(new
                {
                    isInstanceAdmin = _isInstanceAdmin,
                    adminTenantIds = Array.Empty<Guid>(),
                    adminOrganizationIds = Array.Empty<Guid>()
                });
            }

            return Task.FromResult(response);
        }
    }

    private sealed class BlockingAuthorityHandler : HttpMessageHandler
    {
        private int _requests;

        internal int Requests => Volatile.Read(ref _requests);
        internal TaskCompletionSource RequestStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource ReleaseResponse { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _requests);
            RequestStarted.TrySetResult();
            await ReleaseResponse.Task.WaitAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    isInstanceAdmin = false,
                    adminTenantIds = Array.Empty<Guid>(),
                    adminOrganizationIds = Array.Empty<Guid>()
                })
            };
        }
    }

    private sealed class OidcRefreshHandler(
        string rotatedAccessToken,
        string rotatedRefreshToken) : HttpMessageHandler
    {
        private int _tokenRequests;

        internal int TokenRequests => Volatile.Read(ref _tokenRequests);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Get)
            {
                return JsonAsync(
                    """
                    {
                      "issuer":"https://identity.test/realms/ISLAMU-Control-Plane-Admin",
                      "token_endpoint":"https://identity.test/realms/ISLAMU-Control-Plane-Admin/protocol/openid-connect/token"
                    }
                    """);
            }

            Interlocked.Increment(ref _tokenRequests);
            return JsonAsync($$"""
                {
                  "access_token":"{{rotatedAccessToken}}",
                  "refresh_token":"{{rotatedRefreshToken}}",
                  "token_type":"Bearer",
                  "expires_in":600
                }
                """);
        }

        private static Task<HttpResponseMessage> JsonAsync(string json) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
    }

    private sealed class MutableOidcAvailabilityHandler(HttpStatusCode statusCode) : HttpMessageHandler
    {
        private int _discoveryRequests;

        internal HttpStatusCode StatusCode { get; set; } = statusCode;
        internal int DiscoveryRequests => Volatile.Read(ref _discoveryRequests);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _discoveryRequests);
            return Task.FromResult(new HttpResponseMessage(StatusCode)
            {
                Content = new StringContent(
                    """
                    {
                      "issuer":"https://identity.test/realms/ISLAMU-Control-Plane-Admin",
                      "token_endpoint":"https://identity.test/realms/ISLAMU-Control-Plane-Admin/protocol/openid-connect/token"
                    }
                    """,
                    Encoding.UTF8,
                    "application/json")
            });
        }
    }

    private sealed class ManualTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
        internal void Advance(TimeSpan duration) => utcNow += duration;
    }
}
