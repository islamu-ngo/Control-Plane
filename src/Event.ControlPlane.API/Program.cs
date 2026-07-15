// ABOUTME: Composes the private Control Plane API with lower layers and secret-free readiness.
// ABOUTME: Starts only after migrations while independently verifying the current PostgreSQL schema.

using System.Reflection;
using Event.ControlPlane.API.Health;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Deployments;
using Event.ControlPlane.API.Customers;
using Event.ControlPlane.API.Evidence;
using Event.ControlPlane.API.Fleet;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Initialization;
using Event.ControlPlane.API.ManagedInstances;
using Event.ControlPlane.API.Onboarding;
using Event.ControlPlane.API.OpenApi;
using Event.ControlPlane.API.Operations;
using Event.ControlPlane.API.Operators;
using Event.ControlPlane.API.Partners;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Support;
using Event.ControlPlane.API.Webhooks;
using Event.ControlPlane.Application;
using Event.ControlPlane.Infrastructure;
using Event.ControlPlane.Persistence;
using Event.ControlPlane.ServiceDefaults;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Serilog;
using Serilog.Formatting.Compact;

var builder = WebApplication.CreateBuilder(args);
var generatingOpenApi = string.Equals(
    Assembly.GetEntryAssembly()?.GetName().Name,
    "GetDocument.Insider",
    StringComparison.Ordinal);

builder.Logging.ClearProviders();
builder.Host.UseSerilog((context, services, configuration) => configuration
    .MinimumLevel.Information()
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .Enrich.WithEnvironmentName()
    .Enrich.WithMachineName()
    .Enrich.WithProcessId()
    .Enrich.WithThreadId()
    .WriteTo.Console(new RenderedCompactJsonFormatter()),
    writeToProviders: true);
builder.AddControlPlaneServiceDefaults();
builder.Services.AddControlPlaneApiPlatform(builder.Configuration);
builder.Services.AddControlPlaneOpenApi();
builder.Services.AddControlPlaneApplication();
if (!generatingOpenApi)
{
    builder.Services.AddControlPlaneJwtAuthentication(builder.Configuration, builder.Environment);
    builder.Services.AddControlPlanePersistence(builder.Configuration);
    builder.Services.AddControlPlaneInfrastructure(builder.Configuration);
    builder.Services.AddHostedService<ControlPlaneRuntimeExclusivityService>();
    builder.Services.AddSingleton<ControlPlaneWorkerState>();
    builder.Services.AddSingleton<ControlPlaneWorkerReadinessGate>();
    builder.Services.AddProvisioningOperationRunner(builder.Configuration);
    builder.Services.AddOutboundWebhookPublicationWorker(builder.Configuration);
    builder.Services.AddRegistrationChallengeCleanupWorker(builder.Configuration);
    builder.Services.AddHealthChecks()
        .AddCheck<ControlPlaneDatabaseHealthCheck>(
            "control-plane-database",
            failureStatus: HealthStatus.Unhealthy,
            tags: ["ready"])
    .AddCheck<CerbosHealthCheck>(
        "cerbos-authorization",
        failureStatus: HealthStatus.Unhealthy,
        tags: ["ready"])
    .AddCheck<SvixHealthCheck>(
        "svix-publication",
        failureStatus: HealthStatus.Degraded,
        tags: ["ready"])
        .AddCheck<ProtectedStorageHealthCheck>(
            "protected-storage",
            failureStatus: HealthStatus.Unhealthy,
            tags: ["ready"])
        .AddCheck<CoolifyConnectionHealthCheck>(
            "coolify-connections",
            failureStatus: HealthStatus.Unhealthy,
            tags: ["ready"])
        .AddCheck<ManagedInstanceFreshnessHealthCheck>(
            "managed-instance-freshness",
            failureStatus: HealthStatus.Degraded,
            tags: ["ready"])
        .AddCheck<ControlPlaneWorkerHealthCheck>(
            "durable-workers",
            failureStatus: HealthStatus.Unhealthy,
            tags: ["ready"]);
}

var app = builder.Build();

app.UseControlPlaneApiPlatform();
app.MapControlPlaneHealthEndpoints();
app.MapControlPlaneTelemetryEndpoints();
app.MapControlPlaneOpenApi();
app.MapOperatorAuthorityEndpoint();
app.MapOperatorAdministrationEndpoints();
app.MapControlPlaneInitializationEndpoints();
app.MapPartnerEndpoints(generatingOpenApi);
app.MapCustomerEndpoints();
app.MapFleetEndpoints();
app.MapEvidenceEndpoints();
app.MapCustomerProvisioningProfileEndpoints();
app.MapPartnerCustomerEndpoints();
app.MapClientOnboardingEndpoints();
app.MapWebhookPortalEndpoints();
app.MapEventDeploymentEndpoints();
app.MapManagedEventInstanceEndpoints();
app.MapProviderReconciliationEndpoints();
app.MapProvisioningOperationEndpoints();
app.MapSupportGrantEndpoints();
app.MapCoolifyConnectionEndpoints();
app.MapCoolifyDiscoveryEndpoints();
app.MapControllers().WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);
app.ValidateMutationRelations();

await app.RunAsync();
