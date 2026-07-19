// ABOUTME: Starts the private Control Plane migration job with bounded readiness health.
// ABOUTME: Applies EF Core migrations before API replicas receive traffic.

using Event.ControlPlane.MigrationService;
using Event.ControlPlane.Infrastructure;
using Event.ControlPlane.Persistence;
using Event.ControlPlane.ServiceDefaults;
using Microsoft.Extensions.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

builder.AddControlPlaneServiceDefaults(includeOidcReadiness: false);
builder.Services.AddControlPlanePersistence(builder.Configuration);
builder.Services.AddControlPlaneSvixPublisher(builder.Configuration);
builder.Services.AddSingleton<MigrationState>();
builder.Services.AddHostedService<DatabaseMigrationWorker>();
builder.Services.AddHealthChecks()
    .AddCheck<MigrationStateHealthCheck>(
        "migration-state",
        failureStatus: HealthStatus.Unhealthy,
        tags: ["ready"]);

var app = builder.Build();

app.MapControlPlaneHealthEndpoints();

await app.RunAsync();
