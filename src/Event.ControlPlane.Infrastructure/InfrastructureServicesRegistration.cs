// ABOUTME: Registers system-owned Infrastructure adapters required by Control Plane use cases.
// ABOUTME: Uses the platform UTC clock and UUIDv7 generator without adding configuration or dependencies.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Features.Onboarding;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Infrastructure.Authentication;
using Event.ControlPlane.Infrastructure.Callbacks;
using Event.ControlPlane.Infrastructure.Coolify;
using Event.ControlPlane.Infrastructure.EventManagement;
using Event.ControlPlane.Infrastructure.Observability;
using Event.ControlPlane.Infrastructure.Security;
using Event.ControlPlane.Infrastructure.Provisioning;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Event.ControlPlane.Infrastructure;

public static class InfrastructureServicesRegistration
{
    private const string ApplicationName = "Event.ControlPlane";

    public static IServiceCollection AddControlPlaneInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var keyDirectory = RequiredDirectory(configuration, "CredentialProtection:KeyDirectory");
        var credentialDirectory = RequiredDirectory(
            configuration,
            "CredentialProtection:CredentialDirectory");

        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IUuidGenerator, Version7UuidGenerator>();
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentActor, HttpCurrentActor>();
        services.AddScoped<IRequestContext, HttpRequestContext>();
        services.AddDataProtection()
            .SetApplicationName(ApplicationName)
            .PersistKeysToFileSystem(keyDirectory);
        services.AddSingleton(serviceProvider => new ProtectedCredentialStore(
            serviceProvider.GetRequiredService<IDataProtectionProvider>(),
            credentialDirectory));
        services.AddSingleton<IConnectorCredentialStore>(ResolveCredentialStore);
        services.AddSingleton<IMachineCredentialStore>(ResolveCredentialStore);
        services.AddSingleton<IRegistrationBootstrapSecretStore>(ResolveCredentialStore);
        services.AddSingleton<ICallbackSigningSecretStore>(ResolveCredentialStore);
        services.AddSingleton<ICallbackEndpointPolicy, CallbackEndpointPolicy>();
        services.AddSingleton<IDeploymentSecretResolver, ConfigurationDeploymentSecretResolver>();
        services.AddSingleton<IEventStackManifestBuilder, EventStackManifestBuilder>();
        services.AddSingleton<IControlPlaneRegistrationEndpoint, ControlPlaneRegistrationEndpoint>();
        services.AddOptions<EventStackOptions>()
            .Bind(configuration.GetSection(EventStackOptions.SectionName))
            .Validate(
                value => IsImageRepository(value.ApiImageRepository)
                    && IsImageRepository(value.BlazorImageRepository)
                    && IsImageRepository(value.MigrationImageRepository)
                    && Uri.TryCreate(value.ControlPlanePublicUrl, UriKind.Absolute, out var publicUrl)
                    && (publicUrl.Scheme == Uri.UriSchemeHttps
                        || publicUrl.Scheme == Uri.UriSchemeHttp && publicUrl.IsLoopback),
                "EventStack repositories and Control Plane public URL must be valid.")
            .ValidateOnStart();
        services.AddOptions<CoolifyOptions>()
            .Bind(configuration.GetSection(CoolifyOptions.SectionName))
            .Validate(
                value => value.RequestTimeout >= TimeSpan.FromSeconds(1)
                    && value.RequestTimeout <= TimeSpan.FromMinutes(1),
                "Coolify:RequestTimeout must be between one second and one minute.")
            .Validate(
                value => value.MaximumRateLimitDelay >= TimeSpan.Zero
                    && value.MaximumRateLimitDelay <= TimeSpan.FromSeconds(30),
                "Coolify:MaximumRateLimitDelay must be between zero and thirty seconds.")
            .Validate(
                value => value.MaximumResponseBytes is >= 1_024 and <= 4_194_304,
                "Coolify:MaximumResponseBytes must be between 1 KiB and 4 MiB.")
            .Validate(
                value => value.MaximumDiscoveryItems is >= 1 and <= 10_000,
                "Coolify:MaximumDiscoveryItems must be between one and ten thousand.")
            .ValidateOnStart();
        services.AddTransient<CoolifyAuthenticationHandler>();
        services.AddTransient<CoolifyResponseLimitHandler>();
        services.AddTransient<CoolifyProviderTelemetryHandler>();
        services.AddTransient<EventManagementProviderTelemetryHandler>();
        services.AddTransient<CallbackProviderTelemetryHandler>();
        services.AddHttpClient(CoolifyClient.HttpClientName)
            .ConfigureHttpClient((serviceProvider, client) =>
            {
                client.Timeout = serviceProvider
                    .GetRequiredService<IOptions<CoolifyOptions>>()
                    .Value
                    .RequestTimeout;
            })
            .ConfigurePrimaryHttpMessageHandler(serviceProvider =>
            {
                var timeout = serviceProvider
                    .GetRequiredService<IOptions<CoolifyOptions>>()
                    .Value
                    .RequestTimeout;
                return new SocketsHttpHandler
                {
                    AllowAutoRedirect = false,
                    UseCookies = false,
                    ConnectTimeout = timeout
                };
            })
            .AddHttpMessageHandler<CoolifyProviderTelemetryHandler>()
            .AddHttpMessageHandler<CoolifyResponseLimitHandler>()
            .AddHttpMessageHandler<CoolifyAuthenticationHandler>();
        services.AddScoped<ICoolifyClient, CoolifyClient>();
        services.AddHttpClient(EventManagementClient.HttpClientName)
            .ConfigureHttpClient(client => client.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                ConnectTimeout = TimeSpan.FromSeconds(10)
            })
            .AddHttpMessageHandler<EventManagementProviderTelemetryHandler>();
        services.AddScoped<IEventManagementClient, EventManagementClient>();
        services.AddHttpClient(ClientOnboardingCallbackSender.HttpClientName)
            .ConfigureHttpClient(client => client.Timeout = ClientOnboardingCallbackSender.RequestTimeout)
            .ConfigurePrimaryHttpMessageHandler(ClientOnboardingCallbackSender.CreatePrimaryHandler)
            .AddHttpMessageHandler<CallbackProviderTelemetryHandler>();
        services.AddScoped<IClientOnboardingCallbackSender, ClientOnboardingCallbackSender>();
        return services;
    }

    private static DirectoryInfo RequiredDirectory(IConfiguration configuration, string key)
    {
        var path = configuration[key];
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
        {
            throw new InvalidOperationException($"{key} must be an absolute path.");
        }

        return Directory.CreateDirectory(path);
    }

    private static ProtectedCredentialStore ResolveCredentialStore(IServiceProvider serviceProvider) =>
        serviceProvider.GetRequiredService<ProtectedCredentialStore>();

    private static bool IsImageRepository(string value) =>
        !string.IsNullOrWhiteSpace(value)
        && value.Length <= 500
        && !value.Any(char.IsWhiteSpace)
        && value.LastIndexOf(':') <= value.IndexOf('/');

    private sealed class SystemClock : IClock
    {
        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    }

    private sealed class Version7UuidGenerator : IUuidGenerator
    {
        public Guid New() => Guid.CreateVersion7();
    }
}
