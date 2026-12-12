// ABOUTME: Composes the private Control Plane API with lower layers and secret-free readiness.
// ABOUTME: Starts only after migrations while independently verifying the current PostgreSQL schema.

using System.Reflection;
using ControlPlane.API.Health;
using ControlPlane.API.Authentication;
using ControlPlane.API.Infrastructure;
using ControlPlane.API.Initialization;
using ControlPlane.API.ManagedInstances;
using ControlPlane.API.OpenApi;
using ControlPlane.API.Operations;
using ControlPlane.API.Partners;
using ControlPlane.API.Platform;
using ControlPlane.API.Security;
using ControlPlane.API.Webhooks;
using ControlPlane.Application;
using ControlPlane.Infrastructure;
using ControlPlane.Infrastructure.Provisioning;
using ControlPlane.Persistence;
using ControlPlane.ServiceDefaults;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Serilog;
using Serilog.Formatting.Compact;

var builder = WebApplication.CreateBuilder(args);
var generatingOpenApi = string.Equals(
    Assembly.GetEntryAssembly()?.GetName().Name,
    "GetDocument.Insider",
    StringComparison.Ordinal);
if (!generatingOpenApi)
{
    ControlPlaneProductionConfiguration.ValidateProxyBoundary(
        builder.Configuration,
        builder.Environment);
}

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
builder.Services.AddPartnerBootstrapVisibility(builder.Environment.IsDevelopment() || generatingOpenApi);
if (!generatingOpenApi)
{
    builder.Services.AddControlPlaneApplication();
    builder.Configuration.AddControlPlaneDeploymentSecrets(builder.Environment.IsProduction());
    builder.Services.AddControlPlaneJwtAuthentication(builder.Configuration, builder.Environment);
    builder.Services.AddControlPlanePersistence(builder.Configuration);
    builder.Services.AddControlPlaneInfrastructure(builder.Configuration);
    builder.Services.AddHostedService<ControlPlaneRuntimeExclusivityService>();
    builder.Services.AddSingleton<ControlPlaneWorkerState>();
    builder.Services.AddSingleton<ControlPlaneWorkerReadinessGate>();
    builder.Services.AddProvisioningOperationRunner(builder.Configuration);
    builder.Services.AddOutboundWebhookPublicationWorker(builder.Configuration);
    builder.Services.AddRegistrationChallengeCleanupWorker(builder.Configuration);
    builder.Services.AddCredentialFileIntentWorker(builder.Configuration);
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
app.MapControllers();
app.ValidateMutationRelations();

await app.RunAsync();
