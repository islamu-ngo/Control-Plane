// ABOUTME: Registers the private confidential OIDC cookie flow and instance-administrator policy.
// ABOUTME: Requires canonical confidential OIDC configuration before any environment can start.

using Event.ControlPlane.Blazor.Health;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Event.ControlPlane.Blazor.Authentication;

public static class ControlPlaneAuthenticationExtensions
{
    private static readonly TimeSpan CookieLifetime = TimeSpan.FromHours(8);

    public static IServiceCollection AddControlPlaneAuthentication(
        this IServiceCollection services,
        IConfiguration configuration,
        IWebHostEnvironment environment)
    {
        var oidc = BlazorOidcOptions.FromConfiguration(configuration);
        if (!oidc.IsConfigured)
        {
            throw new InvalidOperationException(
                $"Missing required configuration: {string.Join(", ", oidc.MissingRequiredKeys)}.");
        }

        oidc.Validate();
        var authorityBoundary = OidcAuthorityBoundary.Create(
            oidc.Authority!,
            environment.IsDevelopment());

        var (keyDirectory, sessionDirectory) = ResolveSessionDirectories(
            configuration,
            environment);
        services.AddDataProtection()
            .SetApplicationName(ControlPlaneAuthenticationDefaults.DataProtectionApplicationName)
            .PersistKeysToFileSystem(keyDirectory);
        services.AddHealthChecks().AddCheck(
            "data-protection-key-storage",
            new DataProtectionKeyDirectoryHealthCheck(keyDirectory),
            failureStatus: HealthStatus.Unhealthy,
            tags: ["ready"]);
        services.AddSingleton(serviceProvider => new ProtectedTicketStore(
            serviceProvider.GetRequiredService<IDataProtectionProvider>(),
            sessionDirectory,
            serviceProvider.GetRequiredService<ILogger<ProtectedTicketStore>>()));
        services.AddSingleton(oidc);
        services.AddHttpClient(OidcSessionTokenService.HttpClientName, client =>
            {
                client.Timeout = TimeSpan.FromSeconds(5);
                client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                UseCookies = false,
                AllowAutoRedirect = false,
                AutomaticDecompression = System.Net.DecompressionMethods.None,
                MaxResponseHeadersLength = 16,
                ConnectTimeout = TimeSpan.FromSeconds(5)
            })
            .RemoveAllLoggers();
        services.AddSingleton(serviceProvider => new OidcSessionTokenService(
            serviceProvider.GetRequiredService<ProtectedTicketStore>(),
            oidc,
            authorityBoundary,
            serviceProvider.GetRequiredService<IHttpClientFactory>(),
            serviceProvider.GetRequiredService<ILogger<OidcSessionTokenService>>()));
        services.AddScoped<AdminAuthorityClaimsEnricher>();
        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        services.AddScoped<AdminAuthorityTicketValidator>();
        var authentication = services.AddAuthentication(options =>
            {
                options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                options.DefaultAuthenticateScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                options.DefaultSignOutScheme = CookieAuthenticationDefaults.AuthenticationScheme;
            })
            .AddCookie(CookieAuthenticationDefaults.AuthenticationScheme, options =>
            {
                options.Cookie.Name = environment.IsDevelopment()
                    ? ControlPlaneAuthenticationDefaults.DevelopmentCookieName
                    : ControlPlaneAuthenticationDefaults.ProductionCookieName;
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = environment.IsDevelopment()
                    ? CookieSecurePolicy.SameAsRequest
                    : CookieSecurePolicy.Always;
                options.Cookie.Path = "/";
                options.Cookie.MaxAge = CookieLifetime;
                options.ExpireTimeSpan = CookieLifetime;
                options.SlidingExpiration = false;
                options.LoginPath = "/auth/login";
                options.AccessDeniedPath = "/forbidden";
                options.Events.OnSigningIn = async context =>
                {
                    if (context.Principal is not null)
                    {
                        var validator = context.HttpContext.RequestServices
                            .GetRequiredService<AdminAuthorityTicketValidator>();
                        await validator.EnrichNewTicketAsync(
                            context.Principal,
                            context.Properties,
                            context.HttpContext.RequestAborted);
                    }
                };
                options.Events.OnValidatePrincipal = async context =>
                {
                    if (context.Principal is null)
                    {
                        return;
                    }

                    var validator = context.HttpContext.RequestServices
                        .GetRequiredService<AdminAuthorityTicketValidator>();
                    var ticket = new AuthenticationTicket(
                        context.Principal,
                        context.Properties,
                        context.Scheme.Name);
                    var principal = await validator.ValidateAsync(
                        ticket,
                        context.HttpContext.TraceIdentifier,
                        context.HttpContext.RequestAborted);
                    context.ReplacePrincipal(principal);
                };
            });

        authentication.AddOpenIdConnect(OpenIdConnectDefaults.AuthenticationScheme, options =>
            ConfigureOidc(options, oidc, authorityBoundary));
        services.PostConfigure<OpenIdConnectOptions>(
            OpenIdConnectDefaults.AuthenticationScheme,
            options => InstallValidatingConfigurationManager(options, authorityBoundary));

        services.AddOptions<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme)
            .Configure<ProtectedTicketStore>((options, store) => options.SessionStore = store);

        services.AddAuthorizationBuilder()
            .AddPolicy(ControlPlaneAuthenticationDefaults.InstanceAdminPolicy, policy =>
            {
                policy.RequireAuthenticatedUser();
                policy.RequireClaim(ControlPlaneAuthenticationDefaults.InstanceAdminClaim, "true");
            });
        return services;
    }

    private static (DirectoryInfo KeyDirectory, DirectoryInfo SessionDirectory) ResolveSessionDirectories(
        IConfiguration configuration,
        IWebHostEnvironment environment)
    {
        var developmentRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Event.ControlPlane",
            "Development",
            "bff");
        var keyDirectory = ResolveDirectory(
            configuration["BffSession:KeyDirectory"],
            environment,
            Path.Combine(developmentRoot, "data-protection-keys"),
            "BffSession:KeyDirectory");
        var sessionDirectory = ResolveDirectory(
            configuration["BffSession:SessionDirectory"],
            environment,
            Path.Combine(developmentRoot, "sessions"),
            "BffSession:SessionDirectory");
        return (keyDirectory, sessionDirectory);
    }

    private static DirectoryInfo ResolveDirectory(
        string? configuredPath,
        IWebHostEnvironment environment,
        string developmentPath,
        string configurationKey)
    {
        var path = string.IsNullOrWhiteSpace(configuredPath) && environment.IsDevelopment()
            ? developmentPath
            : configuredPath;
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
        {
            throw new InvalidOperationException($"{configurationKey} must be an absolute path.");
        }

        var directory = Directory.CreateDirectory(path);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                directory.FullName,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        return directory;
    }

    private static void ConfigureOidc(
        OpenIdConnectOptions options,
        BlazorOidcOptions oidc,
        OidcAuthorityBoundary authorityBoundary)
    {
        options.Authority = authorityBoundary.NormalizedAuthority;
        options.ClientId = oidc.ClientId!.Trim();
        options.ClientSecret = oidc.ClientSecret!.Trim();
        options.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.ResponseType = OpenIdConnectResponseType.Code;
        options.ResponseMode = OpenIdConnectResponseMode.Query;
        options.UsePkce = true;
        options.SaveTokens = true;
        options.GetClaimsFromUserInfoEndpoint = true;
        options.RequireHttpsMetadata = authorityBoundary.RequiresHttps;
        options.CallbackPath = oidc.CallbackPath;
        options.SignedOutCallbackPath = oidc.SignedOutCallbackPath;
        options.PushedAuthorizationBehavior = PushedAuthorizationBehavior.Disable;
        options.BackchannelHttpHandler = CreateOidcBackchannelHandler();
        options.TokenValidationParameters = new TokenValidationParameters
        {
            NameClaimType = "preferred_username"
        };
        options.Scope.Clear();
        options.Scope.Add("openid");
        options.Scope.Add("profile");
        options.Scope.Add("email");
        options.Events.OnRedirectToIdentityProviderForSignOut = context =>
        {
            var idTokenHint = context.Properties.GetTokenValue("id_token");
            context.ProtocolMessage.IdTokenHint = !string.IsNullOrWhiteSpace(idTokenHint)
                && idTokenHint.Length <= ControlPlaneAuthenticationDefaults.MaximumIdTokenHintLength
                    ? idTokenHint
                    : null;
            return Task.CompletedTask;
        };
        options.Events.OnRemoteFailure = async context =>
        {
            context.HandleResponse();
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            var correlationId = context.HttpContext.TraceIdentifier;
            context.HttpContext.RequestServices
                .GetRequiredService<ILoggerFactory>()
                .CreateLogger("Event.ControlPlane.Blazor.Authentication.Oidc")
                .LogWarning(
                    "OIDC remote authentication failed. CorrelationId {CorrelationId}",
                    correlationId);
            await context.Response.WriteAsJsonAsync(new
            {
                title = "Authentication is temporarily unavailable.",
                status = StatusCodes.Status503ServiceUnavailable,
                correlationId
            });
        };
    }

    private static SocketsHttpHandler CreateOidcBackchannelHandler() => new()
    {
        UseCookies = false,
        AllowAutoRedirect = false,
        AutomaticDecompression = System.Net.DecompressionMethods.None,
        MaxResponseHeadersLength = 16,
        ConnectTimeout = TimeSpan.FromSeconds(5)
    };

    private static void InstallValidatingConfigurationManager(
        OpenIdConnectOptions options,
        OidcAuthorityBoundary authorityBoundary)
    {
        if (options.Configuration is not null)
        {
            throw new InvalidOperationException(
                "Static OIDC configuration is not allowed; refresh-capable discovery is required.");
        }

        var metadataAddress = string.IsNullOrWhiteSpace(options.MetadataAddress)
            ? authorityBoundary.MetadataAddress
            : options.MetadataAddress;
        authorityBoundary.ValidateAddress("metadata_address", metadataAddress);
        var documentRetriever = new BoundaryDocumentRetriever(
            new HttpDocumentRetriever(options.Backchannel)
            {
                RequireHttps = authorityBoundary.RequiresHttps
            },
            authorityBoundary);
        var refreshManager = new ConfigurationManager<OpenIdConnectConfiguration>(
            metadataAddress,
            new ValidatingOpenIdConnectConfigurationRetriever(authorityBoundary),
            documentRetriever)
        {
            AutomaticRefreshInterval = options.AutomaticRefreshInterval,
            RefreshInterval = options.RefreshInterval
        };
        options.Configuration = null;
        options.ConfigurationManager = new ValidatingOpenIdConnectConfigurationManager(
            refreshManager,
            authorityBoundary);
    }
}
