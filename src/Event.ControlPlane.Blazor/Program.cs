// ABOUTME: Composes the private Control Plane Interactive Server host and direct typed API transport.
// ABOUTME: Wires canonical configuration, health, confidential OIDC, browser security, and the Client RCL.

using Event.ControlPlane.Blazor.Authentication;
using Event.ControlPlane.Blazor.Api;
using Event.ControlPlane.Blazor.Components;
using Event.ControlPlane.Blazor.Endpoints;
using Event.ControlPlane.Blazor.Extensions;
using Event.ControlPlane.Blazor.Health;
using Event.ControlPlane.Blazor.Security;
using Event.ControlPlane.Blazor.Services;
using Event.ControlPlane.Client;
using Event.ControlPlane.Client.Extensions;
using Event.ControlPlane.Client.Services;
using Event.ControlPlane.ServiceDefaults;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MudBlazor.Services;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
ControlPlaneProductionConfiguration.ValidateProxyBoundary(
    builder.Configuration,
    builder.Environment);

builder.Host.UseSerilog((context, services, configuration) =>
    configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext(),
    writeToProviders: true);

builder.AddControlPlaneServiceDefaults();
builder.Services.AddControlPlaneProxyTrust(builder.Configuration);
builder.Services.AddHttpContextAccessor();
builder.Services.AddOptions();
builder.Services.AddAntiforgery(options =>
{
    options.Cookie.Name = builder.Environment.IsDevelopment()
        ? "event-control-plane-antiforgery-dev"
        : "__Host-event-control-plane-antiforgery";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    options.Cookie.Path = "/";
});
builder.Services.AddControlPlaneAuthentication(
    builder.Configuration,
    builder.Environment);
builder.Services.AddSingleton<CircuitSessionAccessor>();
builder.Services.AddScoped<CircuitHandler, ControlPlaneCircuitHandler>();

builder.Services.AddMudServices(config =>
{
    config.PopoverOptions.Duration = TimeSpan.FromMilliseconds(300);
    config.SnackbarConfiguration.PositionClass = MudBlazor.Defaults.Classes.Position.BottomCenter;
    config.SnackbarConfiguration.PreventDuplicates = true;
    config.SnackbarConfiguration.NewestOnTop = true;
    config.SnackbarConfiguration.ShowCloseIcon = true;
    config.SnackbarConfiguration.VisibleStateDuration = 5000;
    config.SnackbarConfiguration.HideTransitionDuration = 200;
    config.SnackbarConfiguration.ShowTransitionDuration = 200;
});
builder.Services.AddEventControlPlaneClient();

var apiBaseUri = builder.Configuration.GetControlPlaneApiBaseUri();
builder.Services.AddHttpClient<ControlPlaneApiHealthCheck>(client =>
{
    client.BaseAddress = new Uri(apiBaseUri, "/");
    client.Timeout = ControlPlaneApiHealthCheck.Timeout;
})
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        UseCookies = false,
        AllowAutoRedirect = false
    });
builder.Services.AddHealthChecks()
    .AddCheck<ControlPlaneApiHealthCheck>(
        "control-plane-api",
        failureStatus: HealthStatus.Unhealthy,
        tags: ["ready"])
    .AddCheck<ProtectedTicketStoreHealthCheck>(
        "protected-ticket-storage",
        failureStatus: HealthStatus.Unhealthy,
        tags: ["ready"])
    .AddCheck<HostStoppingHealthCheck>(
        "host-stopping",
        failureStatus: HealthStatus.Unhealthy,
        tags: ["ready"]);
builder.Services.AddHttpClient(AdminAuthorityClaimsEnricher.HttpClientName, client =>
{
    client.BaseAddress = apiBaseUri;
    client.Timeout = TimeSpan.FromSeconds(5);
})
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        UseCookies = false,
        AllowAutoRedirect = false
    });
builder.Services.AddTransient<UserAccessTokenHandler>();
builder.Services.AddHttpClient<BootstrapBffService>(client =>
{
    client.BaseAddress = apiBaseUri;
    client.Timeout = TimeSpan.FromSeconds(65);
})
    .AddHttpMessageHandler<UserAccessTokenHandler>()
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        UseCookies = false,
        AllowAutoRedirect = false
    });
builder.Services.AddHttpClient<IControlPlaneApiClient, ControlPlaneApiClient>(client =>
{
    client.BaseAddress = apiBaseUri;
    client.Timeout = TimeSpan.FromSeconds(65);
})
    .AddHttpMessageHandler<UserAccessTokenHandler>()
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        UseCookies = false,
        AllowAutoRedirect = false
    });

builder.Services.AddScoped<FleetControlPlaneApiAdapter>();
builder.Services.AddScoped<IControlPlanePartnerService>(provider =>
    provider.GetRequiredService<FleetControlPlaneApiAdapter>());
builder.Services.AddScoped<IControlPlaneCustomerService>(provider =>
    provider.GetRequiredService<FleetControlPlaneApiAdapter>());
builder.Services.AddScoped<IControlPlaneInfrastructureService>(provider =>
    provider.GetRequiredService<FleetControlPlaneApiAdapter>());
builder.Services.AddScoped<IControlPlaneDeploymentService>(provider =>
    provider.GetRequiredService<FleetControlPlaneApiAdapter>());
builder.Services.AddScoped<IControlPlaneManagedInstanceService>(provider =>
    provider.GetRequiredService<FleetControlPlaneApiAdapter>());
builder.Services.AddScoped<IControlPlaneFleetOperationsService>(provider =>
    provider.GetRequiredService<FleetControlPlaneApiAdapter>());
builder.Services.AddScoped<IControlPlaneWebhookPublicationService>(provider =>
    provider.GetRequiredService<FleetControlPlaneApiAdapter>());
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

app.UseForwardedHeaders();
app.UseControlPlaneSecurityHeaders();

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapControlPlaneHealthEndpoints();
app.MapControlPlaneAuthEndpoints();
app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddAdditionalAssemblies(ControlPlaneClientAssembly.Value)
    .RequireAuthorization(ControlPlaneAuthenticationDefaults.InstanceAdminPolicy);

await app.RunAsync();
