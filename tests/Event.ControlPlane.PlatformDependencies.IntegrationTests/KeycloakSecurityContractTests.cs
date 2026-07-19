extern alias BlazorHost;

// ABOUTME: Verifies real Keycloak login, token denial, operator lifecycle, outage, and opaque BFF storage.
// ABOUTME: Exercises production OIDC, JWT, Application, and EF behavior without an authentication bypass.

using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Features.Initialization;
using Event.ControlPlane.Application.Features.Operators;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Blazor.Authentication;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Persistence;
using Event.ControlPlane.Persistence.Repositories;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TUnit.Core;

namespace Event.ControlPlane.PlatformDependencies.IntegrationTests;

public sealed class KeycloakSecurityContractTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 14, 23, 30, 0, TimeSpan.Zero);

    [Test]
    public async Task RealKeycloak_EnforcesPrivateHumanAuthorityAndFailClosedSessions()
    {
        await using var testLock = await PlatformTestLock.AcquireAsync();
        await using var platform = await RealKeycloakFixture.StartAsync();
        await RealCerbosAuthorizationAssertions.AssertAsync(platform);
        await RealSvixAssertions.AssertAsync(platform);
        var stateRoot = Path.Combine(Path.GetTempPath(), $"cp-keycloak-{Guid.CreateVersion7():N}");
        try
        {
            await CreateSecuritySchemaAsync(platform.DatabaseConnectionString);
            await using var blazor = new RealBlazorFactory(platform.Authority, stateRoot);
            using var browser = blazor.CreateHttpsClient();
            var login = await LoginBlazorAsync(platform, blazor, browser);

            await Assert.That(login.AuthorizationUri.Query).Contains("code_challenge_method=S256");
            await Assert.That(login.AuthorizationUri.Query).Contains("response_type=code");
            await Assert.That(login.AccessToken).IsNotNullOrWhiteSpace();
            await Assert.That(Subject(login.AccessToken)).IsEqualTo(login.Subject);
            await AssertOpaqueSessionAsync(stateRoot, login);

            var operatorScenario = new OperatorScenario(platform.DatabaseConnectionString, login.Subject);
            await operatorScenario.AssertBootstrapOwnerAsync();
            await AssertHumanPoliciesAsync(
                platform.Authority,
                login.AccessToken,
                operatorScenario,
                enrollmentExpected: true,
                operatorExpected: true);
            using (await platform.CreateOperatorUserAsync(
                       "operator-two",
                       "second-local-development-only"))
            {
                var secondTokens = await platform.AuthorizeCodeAsync(
                    "ISLAMU-Control-Plane-Admin",
                    "local-development-only",
                    "operator-two",
                    "second-local-development-only");
                await operatorScenario.AssertPendingActivationRolesAndLastOwnerAsync(
                    platform.Authority,
                    secondTokens.AccessToken);
            }
            await AssertTokenDenialsAsync(platform, operatorScenario, login);
            await AssertRefreshRevocationAndOutageAsync(platform, blazor, browser, stateRoot, login);
        }
        finally
        {
            try
            {
                if (Directory.Exists(stateRoot))
                {
                    Directory.Delete(stateRoot, recursive: true);
                }
            }
            catch (IOException)
            {
            }
        }
    }

    private static async Task<BlazorLogin> LoginBlazorAsync(
        RealKeycloakFixture platform,
        RealBlazorFactory factory,
        HttpClient browser)
    {
        using var challenge = await browser.GetAsync("/auth/login");
        await Assert.That(challenge.StatusCode).IsEqualTo(HttpStatusCode.Redirect);
        var authorizationUri = challenge.Headers.Location
            ?? throw new InvalidOperationException("The BFF did not start OIDC authorization.");
        var callback = await platform.SubmitLoginAsync(
            authorizationUri,
            "operator",
            "local-development-only");
        using var completion = await browser.GetAsync(callback.PathAndQuery);
        await Assert.That(completion.StatusCode).IsEqualTo(HttpStatusCode.Redirect);
        var sessionFile = new DirectoryInfo(factory.SessionDirectory)
            .GetFiles("session-*.ticket")
            .Single();
        var id = Path.GetFileNameWithoutExtension(sessionFile.Name)["session-".Length..];
        var sessionKey = $"session:{id}";
        var store = factory.Services.GetRequiredService<ProtectedTicketStore>();
        var ticket = await store.RetrieveAsync(sessionKey)
            ?? throw new InvalidOperationException("The BFF did not persist its authenticated ticket.");
        var subject = ticket.Principal.FindFirstValue("sub")
            ?? ticket.Principal.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? throw new InvalidOperationException("The real identity token had no subject.");
        var accessToken = ticket.Properties.GetTokenValue("access_token")!;
        var idToken = ticket.Properties.GetTokenValue("id_token")!;
        var refreshToken = ticket.Properties.GetTokenValue("refresh_token")!;
        var cookie = completion.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? string.Join(";", cookies)
            : string.Empty;
        return new BlazorLogin(
            authorizationUri,
            sessionKey,
            subject,
            accessToken,
            idToken,
            refreshToken,
            cookie);
    }

    private static async Task AssertOpaqueSessionAsync(string stateRoot, BlazorLogin login)
    {
        var file = new DirectoryInfo(Path.Combine(stateRoot, "sessions"))
            .GetFiles("session-*.ticket")
            .Single();
        var bytes = await File.ReadAllBytesAsync(file.FullName);
        await Assert.That(Contains(bytes, Encoding.UTF8.GetBytes(login.AccessToken))).IsFalse();
        await Assert.That(Contains(bytes, Encoding.UTF8.GetBytes(login.RefreshToken))).IsFalse();
        await Assert.That(Contains(bytes, Encoding.UTF8.GetBytes(login.Subject))).IsFalse();
        await Assert.That(login.BrowserCookie).DoesNotContain(login.AccessToken);
        await Assert.That(login.BrowserCookie).DoesNotContain(login.RefreshToken);
        await Assert.That(login.BrowserCookie).DoesNotContain("eyJ");
    }

    private static async Task AssertTokenDenialsAsync(
        RealKeycloakFixture platform,
        OperatorScenario scenario,
        BlazorLogin login)
    {
        var wrongIssuer = await platform.AuthorizeCodeAsync(
            "event-control-plane-wrong-issuer",
            "wrong-issuer-local-development-only",
            scope: null);
        await AssertHumanAuthenticationFailsAsync(platform.Authority, wrongIssuer.AccessToken, scenario);
        await AssertHumanAuthenticationFailsAsync(platform.Authority, login.IdToken, scenario);
        var partner = await platform.GetPartnerTokenAsync();
        await AssertHumanAuthenticationFailsAsync(platform.Authority, partner.AccessToken, scenario);

        using (await platform.DetachOperatorScopeAsync())
        {
            var noScope = await platform.AuthorizeCodeAsync(
                "ISLAMU-Control-Plane-Admin",
                "local-development-only");
            await AssertHumanPoliciesAsync(
                platform.Authority,
                noScope.AccessToken,
                scenario,
                enrollmentExpected: false,
                operatorExpected: false);
        }

        var missingSubject = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("azp", "islamu-event-control-plane"), new Claim("sid", "session-only")],
            "test"));
        await Assert.That(ControlPlaneJwtAuthenticationExtensions.RequiredSubject(missingSubject)).IsNull();
    }

    private static async Task AssertRefreshRevocationAndOutageAsync(
        RealKeycloakFixture platform,
        RealBlazorFactory factory,
        HttpClient browser,
        string stateRoot,
        BlazorLogin login)
    {
        var store = factory.Services.GetRequiredService<ProtectedTicketStore>();
        var tokens = factory.Services.GetRequiredService<OidcSessionTokenService>();
        var ticket = await store.RetrieveAsync(login.SessionKey)
            ?? throw new InvalidOperationException("The authenticated session disappeared.");
        ExpireAccessToken(ticket);
        await store.RenewAsync(login.SessionKey, ticket);
        var refreshed = await tokens.GetAccessTokenAsync(ticket, "real-refresh", CancellationToken.None);
        await Assert.That(refreshed).IsNotNullOrWhiteSpace();

        ticket = await store.RetrieveAsync(login.SessionKey)
            ?? throw new InvalidOperationException("The refreshed session disappeared.");
        await tokens.RevokeRefreshTokenAsync(ticket, "real-revoke", CancellationToken.None);
        ExpireAccessToken(ticket);
        await store.RenewAsync(login.SessionKey, ticket);
        await Assert.That(await tokens.GetAccessTokenAsync(ticket, "revoked-refresh", CancellationToken.None))
            .IsNull();
        await Assert.That(await store.RetrieveAsync(login.SessionKey)).IsNull();

        var outageBrowser = factory.CreateHttpsClient();
        var outageLogin = await LoginBlazorAsync(platform, factory, outageBrowser);
        ticket = await store.RetrieveAsync(outageLogin.SessionKey)
            ?? throw new InvalidOperationException("The outage session disappeared.");
        ExpireAccessToken(ticket);
        await store.RenewAsync(outageLogin.SessionKey, ticket);
        await platform.StopKeycloakAsync();
        await Assert.That(await tokens.GetAccessTokenAsync(ticket, "provider-outage", CancellationToken.None))
            .IsNull();
        await Assert.That(await store.RetrieveAsync(outageLogin.SessionKey)).IsNotNull();

        using var anonymous = factory.CreateHttpsClient();
        using var challenge = await anonymous.GetAsync("/auth/login");
        await Assert.That(challenge.StatusCode).IsEqualTo(HttpStatusCode.Redirect);
        await Assert.That(challenge.Headers.Location?.AbsoluteUri).StartsWith(platform.Authority);
        await Assert.That(challenge.Headers.TryGetValues("Set-Cookie", out var cookies)
            && cookies.Any(value => value.Contains(".AspNetCore.Cookies", StringComparison.Ordinal)))
            .IsFalse();
        outageBrowser.Dispose();
    }

    private static async Task AssertHumanAuthenticationFailsAsync(
        string authority,
        string token,
        ICurrentActorEnricher enricher)
    {
        await using var provider = CreateJwtProvider(authority, enricher);
        await using var scope = provider.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token).ToString();
        var authentication = await context.AuthenticateAsync(
            ControlPlaneJwtAuthenticationExtensions.HumanOperatorAuthenticationScheme);
        await Assert.That(authentication.Succeeded).IsFalse();
    }

    private static async Task AssertHumanPoliciesAsync(
        string authority,
        string token,
        ICurrentActorEnricher enricher,
        bool enrollmentExpected,
        bool operatorExpected)
    {
        await using var provider = CreateJwtProvider(authority, enricher);
        await using var scope = provider.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token).ToString();
        var authentication = await context.AuthenticateAsync(
            ControlPlaneJwtAuthenticationExtensions.HumanOperatorAuthenticationScheme);
        await Assert.That(authentication.Succeeded).IsTrue();
        var principal = authentication.Principal
            ?? throw new InvalidOperationException("The real access token produced no principal.");
        var authorization = scope.ServiceProvider.GetRequiredService<IAuthorizationService>();
        var enrollment = await authorization.AuthorizeAsync(
            principal,
            context,
            ControlPlaneJwtAuthenticationExtensions.HumanEnrollmentPolicy);
        var ordinary = await authorization.AuthorizeAsync(
            principal,
            context,
            ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy);
        if (operatorExpected)
        {
            await Assert.That(context.Items[RequestContextKeys.CurrentActorKind])
                .IsEqualTo(CurrentActorKind.HumanOperator);
            var profile = context.Items[RequestContextKeys.CurrentActorProfile] as CurrentActorProfile
                ?? throw new InvalidOperationException("JWT validation did not attach an operator profile.");
            await Assert.That(profile.OperatorStatus).IsEqualTo(OperatorAccountStatus.Active);
            await Assert.That(profile.Roles.Count).IsGreaterThan(0);
            await Assert.That(principal.IsInRole("control-plane-operator")).IsTrue();
            await Assert.That(principal.Claims
                    .Where(claim => claim.Type is "scope" or "scp")
                    .SelectMany(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)))
                .Contains("control-plane.operator");
        }
        await Assert.That(enrollment.Succeeded).IsEqualTo(enrollmentExpected);
        await Assert.That(ordinary.Succeeded).IsEqualTo(operatorExpected);
    }

    private static ServiceProvider CreateJwtProvider(
        string authority,
        ICurrentActorEnricher enricher)
    {
        var values = new Dictionary<string, string?>
        {
            ["ApiJwt:Authority"] = authority,
            ["ApiJwt:Audience"] = "event-control-plane-api",
            ["ApiJwt:AuthorizedParties:0"] = "islamu-event-control-plane",
            ["PartnerMachineJwt:Authority"] = authority,
            ["PartnerMachineJwt:Audience"] = "event-control-plane-api",
            ["PartnerMachineJwt:AuthorizedParties:0"] = "event-control-plane-partner-automation"
        };
        var services = new ServiceCollection();
        services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Warning));
        services.AddSingleton(enricher);
        services.AddControlPlaneJwtAuthentication(
            new ConfigurationBuilder().AddInMemoryCollection(values).Build(),
            new TestEnvironment());
        return services.BuildServiceProvider();
    }

    private static void ExpireAccessToken(AuthenticationTicket ticket) =>
        ticket.Properties.UpdateTokenValue(
            "expires_at",
            DateTimeOffset.UtcNow.AddMinutes(-1).ToString("O"));

    private static bool Contains(byte[] source, byte[] value) =>
        source.AsSpan().IndexOf(value) >= 0;

    private static string Subject(string jwt)
    {
        var payload = jwt.Split('.')[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
        using var document = System.Text.Json.JsonDocument.Parse(Convert.FromBase64String(payload));
        return document.RootElement.GetProperty("sub").GetString()
            ?? throw new InvalidOperationException("The real token had no subject.");
    }

    private static async Task CreateSecuritySchemaAsync(string connectionString)
    {
        await using var context = CreateContext(connectionString);
        await context.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE operator_accounts (
                id uuid PRIMARY KEY,
                keycloak_subject varchar(200) NOT NULL UNIQUE,
                status varchar(20) NOT NULL,
                revision bigint NOT NULL,
                created_at timestamptz NOT NULL,
                updated_at timestamptz NOT NULL
            );
            CREATE TABLE operator_role_assignments (
                operator_account_id uuid NOT NULL REFERENCES operator_accounts(id) ON DELETE CASCADE,
                role varchar(32) NOT NULL,
                assigned_at timestamptz NOT NULL,
                PRIMARY KEY (operator_account_id, role)
            );
            CREATE TABLE control_plane_initialization (
                id integer PRIMARY KEY,
                is_closed boolean NOT NULL,
                closed_by_operator_account_id uuid NULL REFERENCES operator_accounts(id),
                closed_at timestamptz NULL,
                revision bigint NOT NULL,
                created_at timestamptz NOT NULL,
                updated_at timestamptz NOT NULL
            );
            CREATE TABLE bootstrap_proofs (
                proof_hash bytea PRIMARY KEY,
                subject varchar(200) NOT NULL,
                expires_at timestamptz NOT NULL,
                consumed_at timestamptz NULL,
                CHECK (octet_length(proof_hash) = 32),
                CHECK (consumed_at IS NULL OR consumed_at < expires_at)
            );
            CREATE INDEX ix_bootstrap_proofs_subject_expires_at ON bootstrap_proofs(subject, expires_at);
            """);
        await context.ControlPlaneInitialization.AddAsync(ControlPlaneInitialization.CreateOpen(Now));
        await context.SaveChangesAsync();
    }

    private static ControlPlaneDbContext CreateContext(string connectionString) =>
        new(new DbContextOptionsBuilder<ControlPlaneDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention()
            .Options);

    private sealed record BlazorLogin(
        Uri AuthorizationUri,
        string SessionKey,
        string Subject,
        string AccessToken,
        string IdToken,
        string RefreshToken,
        string BrowserCookie);

    private sealed class RealBlazorFactory(string authority, string stateRoot)
        : WebApplicationFactory<BlazorHost::Program>
    {
        internal string SessionDirectory { get; } = Path.Combine(stateRoot, "sessions");

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("BlazorOidc:Authority", authority);
            builder.UseSetting("BlazorOidc:ClientId", "islamu-event-control-plane");
            builder.UseSetting("BlazorOidc:ClientSecret", "local-development-only");
            builder.UseSetting("ControlPlaneApi:BaseUrl", "http://127.0.0.1:1/");
            builder.UseSetting("BffSession:KeyDirectory", Path.Combine(stateRoot, "keys"));
            builder.UseSetting("BffSession:SessionDirectory", SessionDirectory);
        }

        internal HttpClient CreateHttpsClient() =>
            CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = true,
                BaseAddress = new Uri("https://localhost")
            });
    }

    private sealed class OperatorScenario(string connectionString, string ownerSubject)
        : ICurrentActorEnricher
    {
        private readonly MutableActor _actor = new();
        private readonly FixedClock _clock = new();

        internal async Task AssertBootstrapOwnerAsync()
        {
            var pending = await EnrichHumanAsync(ownerSubject, null, CancellationToken.None);
            await Assert.That(pending.OperatorStatus).IsEqualTo(OperatorAccountStatus.Pending);
            _actor.Set(ownerSubject, pending);

            await using var context = CreateContext(connectionString);
            var unitOfWork = new ControlPlaneUnitOfWork(context);
            var credentialIntents = new CredentialFileIntentCoordinator(
                new CredentialFileIntentRepository(context),
                unitOfWork,
                _clock,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<
                    CredentialFileIntentCoordinator>.Instance);
            var bootstrap = new ControlPlaneBootstrapService(
                _actor,
                new ControlPlaneInitializationRepository(context),
                new OperatorAccountRepository(context),
                new BootstrapProofRepository(context),
                new FixedSecretStore("bootstrap-local-development-only"),
                credentialIntents,
                unitOfWork,
                _clock);
            var issue = await bootstrap.IssueProofAsync(
                "bootstrap-local-development-only".AsMemory(),
                CancellationToken.None);
            await Assert.That(issue.Status).IsEqualTo(BootstrapProofIssueStatus.Issued);
            await Assert.That(issue.Proof).IsNotNullOrWhiteSpace();
            var claim = await bootstrap.ClaimFirstOwnerAsync(
                issue.Proof!.AsMemory(),
                CancellationToken.None);
            await Assert.That(claim.Status).IsEqualTo(BootstrapClaimStatus.Claimed);

            var active = await EnrichHumanAsync(ownerSubject, null, CancellationToken.None);
            await Assert.That(active.OperatorStatus).IsEqualTo(OperatorAccountStatus.Active);
            await Assert.That(active.Roles).Contains(nameof(OperatorRole.Owner));
            _actor.Set(ownerSubject, active);
        }

        internal async Task AssertPendingActivationRolesAndLastOwnerAsync(
            string authority,
            string accessToken)
        {
            var subject = Subject(accessToken);
            var pending = await EnrichHumanAsync(subject, null, CancellationToken.None);
            await Assert.That(pending.OperatorStatus).IsEqualTo(OperatorAccountStatus.Pending);
            await AssertHumanPoliciesAsync(
                authority,
                accessToken,
                this,
                enrollmentExpected: true,
                operatorExpected: false);

            var owner = await EnrichHumanAsync(ownerSubject, null, CancellationToken.None);
            _actor.Set(ownerSubject, owner);
            await using var context = CreateContext(connectionString);
            var handler = new OperatorAdministrationHandler(
                new OperatorAccountRepository(context),
                new ControlPlaneInitializationRepository(context),
                new ControlPlaneUnitOfWork(context),
                _actor,
                _clock);
            var activation = await handler.Handle(
                new ActivateOperatorCommand(
                    pending.OperatorAccountId,
                    1,
                    [OperatorRole.OperationsEngineer]),
                CancellationToken.None);
            await Assert.That(activation.IsSuccess).IsTrue();
            var grant = await handler.Handle(
                new GrantOperatorRoleCommand(
                    pending.OperatorAccountId,
                    activation.Value!.Revision,
                    OperatorRole.Auditor),
                CancellationToken.None);
            await Assert.That(grant.IsSuccess).IsTrue();
            await Assert.That(grant.Value!.Roles).Contains(OperatorRole.OperationsEngineer);
            await Assert.That(grant.Value.Roles).Contains(OperatorRole.Auditor);
            await AssertHumanPoliciesAsync(
                authority,
                accessToken,
                this,
                enrollmentExpected: true,
                operatorExpected: true);

            var disabled = await handler.Handle(
                new DisableOperatorCommand(pending.OperatorAccountId, grant.Value.Revision),
                CancellationToken.None);
            await Assert.That(disabled.IsSuccess).IsTrue();
            await AssertHumanPoliciesAsync(
                authority,
                accessToken,
                this,
                enrollmentExpected: false,
                operatorExpected: false);
            var lastOwner = await handler.Handle(
                new DisableOperatorCommand(owner.OperatorAccountId, 2),
                CancellationToken.None);
            await Assert.That(lastOwner.IsSuccess).IsFalse();
            await Assert.That(lastOwner.Error?.Code).IsEqualTo("last_active_owner_required");
        }

        public async Task<CurrentActorProfile> EnrichHumanAsync(
            string subject,
            Guid? requestedSupportGrantId,
            CancellationToken cancellationToken)
        {
            await using var context = CreateContext(connectionString);
            var enricher = new CurrentActorEnricher(
                new OperatorAccountRepository(context),
                new SupportGrantRepository(context),
                new ControlPlaneUnitOfWork(context),
                new Version7UuidGenerator(),
                _clock);
            return await enricher.EnrichHumanAsync(
                subject,
                requestedSupportGrantId,
                cancellationToken);
        }
    }

    private sealed class MutableActor : ICurrentActor
    {
        public bool IsAuthenticated { get; private set; }
        public CurrentActorKind Kind { get; private set; }
        public string? Subject { get; private set; }
        public Guid? PartnerAccountId => null;
        public IReadOnlySet<string> Roles { get; private set; } = new HashSet<string>();
        public IReadOnlySet<string> Scopes { get; private set; } = new HashSet<string>();
        public Guid? SupportGrantId => null;
        public Guid? OperatorAccountId { get; private set; }
        public OperatorAccountStatus? OperatorStatus { get; private set; }

        internal void Set(string subject, CurrentActorProfile profile)
        {
            IsAuthenticated = true;
            Kind = CurrentActorKind.HumanOperator;
            Subject = subject;
            OperatorAccountId = profile.OperatorAccountId;
            OperatorStatus = profile.OperatorStatus;
            Roles = profile.Roles;
            Scopes = new HashSet<string>(["control-plane.operator"], StringComparer.Ordinal);
        }
    }

    private sealed class FixedSecretStore(string value) : IDeploymentBootstrapSecretStore
    {
        public Task<TResult> UseAsync<TResult>(
            UseCredentialAsync<TResult> useSecret,
            CancellationToken cancellationToken) =>
            useSecret(value.AsMemory(), cancellationToken);

        public Task RotateAsync(ReadOnlyMemory<char> replacement, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }

    private sealed class Version7UuidGenerator : IUuidGenerator
    {
        public Guid New() => Guid.CreateVersion7();
    }

    private sealed class TestEnvironment : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "PlatformDependenciesTests";
        public string WebRootPath { get; set; } = Directory.GetCurrentDirectory();
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = Directory.GetCurrentDirectory();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
