// ABOUTME: Creates isolated private Control Plane hosts for Development and Production integration tests.
// ABOUTME: Forces explicit canonical configuration so machine user-secrets cannot affect test outcomes.

using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Event.ControlPlane.Blazor.IntegrationTests;

internal sealed class ControlPlaneApplicationFactory(
    string environment = "Development",
    IReadOnlyDictionary<string, string?>? overrides = null,
    bool authenticated = false,
    Action<IServiceCollection>? configureServices = null)
    : WebApplicationFactory<Program>
{
    private static readonly string BffStateRoot = Path.Combine(
        Path.GetTempPath(),
        "Event.ControlPlane.Blazor.IntegrationTests",
        Environment.ProcessId.ToString());
    internal static string BffKeyDirectory { get; } = Path.Combine(BffStateRoot, "keys");
    internal static string BffSessionDirectory { get; } = Path.Combine(BffStateRoot, "sessions");
    internal static IReadOnlyDictionary<string, string?> ConfiguredOidc { get; } =
        new Dictionary<string, string?>
        {
            ["BlazorOidc:Authority"] = "https://identity.test/realms/ISLAMU-Control-Plane-Admin",
            ["BlazorOidc:ClientId"] = "islamu-event-control-plane",
            ["BlazorOidc:ClientSecret"] = "test-only-client-secret",
            ["ControlPlaneApi:BaseUrl"] = "https://api.test/",
            ["BffSession:KeyDirectory"] = BffKeyDirectory,
            ["BffSession:SessionDirectory"] = BffSessionDirectory,
            ["AllowedHosts"] = "localhost",
            ["ForwardedHeaders:AllowedHosts:0"] = "localhost",
            ["ForwardedHeaders:KnownNetworks:0"] = "127.0.0.1/32"
        };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        var values = new Dictionary<string, string?>(ConfiguredOidc);

        foreach (var pair in overrides ?? new Dictionary<string, string?>())
        {
            values[pair.Key] = pair.Value;
        }

        foreach (var pair in values)
        {
            builder.UseSetting(pair.Key, pair.Value);
        }

        if (authenticated || configureServices is not null)
        {
            builder.ConfigureTestServices(services =>
            {
                if (authenticated)
                {
                    services.AddAuthentication(options =>
                    {
                        options.DefaultAuthenticateScheme = TestAuthenticationHandler.SchemeName;
                        options.DefaultChallengeScheme = TestAuthenticationHandler.SchemeName;
                    })
                    .AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(
                        TestAuthenticationHandler.SchemeName,
                        _ => { });
                }

                configureServices?.Invoke(services);
            });
        }
    }

    internal HttpClient CreateHttpsClient(bool allowAutoRedirect = false) =>
        CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = allowAutoRedirect,
            BaseAddress = new Uri("https://localhost")
        });

    private sealed class TestAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        internal const string SchemeName = "ControlPlaneIntegrationTest";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var principal = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, "integration-operator")],
                SchemeName));
            return Task.FromResult(AuthenticateResult.Success(
                new AuthenticationTicket(principal, SchemeName)));
        }
    }
}
