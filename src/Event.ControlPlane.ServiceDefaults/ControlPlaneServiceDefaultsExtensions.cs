// ABOUTME: Registers private Control Plane health and OpenTelemetry service defaults.
// ABOUTME: Exposes secret-free health plus low-cardinality OTLP and Prometheus telemetry.

using Event.ControlPlane.ServiceDefaults.Health;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Event.ControlPlane.ServiceDefaults;

public static class ControlPlaneServiceDefaultsExtensions
{
    private const string SuppressHttpClientTraceOptionName =
        "Event.ControlPlane.SuppressHttpClientTrace";
    public const string ActivitySourceName = "Event.ControlPlane";
    public const string MeterName = "Event.ControlPlane";
    public const int ManagementPort = 9090;

    public static WebApplicationBuilder AddControlPlaneServiceDefaults(
        this WebApplicationBuilder builder,
        bool includeOidcReadiness = true)
    {
        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(builder.Environment.ApplicationName))
            .WithMetrics(metrics => metrics
                .AddMeter(MeterName)
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddPrometheusExporter())
            .WithTracing(tracing => tracing
                .AddSource(ActivitySourceName)
                .AddAspNetCoreInstrumentation(options =>
                    options.Filter = context => !IsOperationalEndpoint(context.Request.Path))
                .AddHttpClientInstrumentation(options =>
                    options.FilterHttpRequestMessage = request =>
                        !request.Options.TryGetValue(
                            new HttpRequestOptionsKey<bool>(SuppressHttpClientTraceOptionName),
                            out bool suppress)
                        || !suppress)
                .AddNpgsql());
        if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
        {
            builder.Services.AddOpenTelemetry().UseOtlpExporter();
        }

        IHealthChecksBuilder healthChecks = builder.Services.AddHealthChecks()
            .AddCheck("self", () => HealthCheckResult.Healthy(), tags: ["live"]);
        if (includeOidcReadiness)
        {
            builder.Services.AddHttpClient(OidcDiscoveryHealthCheck.HttpClientName, client =>
                client.Timeout = OidcDiscoveryHealthCheck.Timeout)
                .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
                {
                    UseCookies = false,
                    AllowAutoRedirect = false,
                    AutomaticDecompression = System.Net.DecompressionMethods.None,
                    MaxResponseHeadersLength = 16,
                    ConnectTimeout = TimeSpan.FromSeconds(5)
                })
                .RemoveAllLoggers();
            healthChecks.AddCheck<OidcDiscoveryHealthCheck>(
                "oidc-discovery",
                failureStatus: HealthStatus.Unhealthy,
                tags: ["ready"]);
        }

        return builder;
    }

    public static WebApplication MapControlPlaneHealthEndpoints(this WebApplication app)
    {
        app.MapHealthChecks("/alive", OptionsFor("live")).AllowAnonymous().ExcludeFromDescription();
        app.MapHealthChecks("/health", OptionsFor("ready")).AllowAnonymous().ExcludeFromDescription();
        return app;
    }

    public static WebApplication MapControlPlaneTelemetryEndpoints(this WebApplication app)
    {
        app.MapPrometheusScrapingEndpoint("/metrics")
            .AddEndpointFilter(async (context, next) =>
                context.HttpContext.Connection.LocalPort == ManagementPort
                    ? await next(context)
                    : Results.NotFound())
            .AllowAnonymous()
            .ExcludeFromDescription();
        return app;
    }

    private static bool IsOperationalEndpoint(PathString path) =>
        path.StartsWithSegments("/alive")
        || path.StartsWithSegments("/health")
        || path.StartsWithSegments("/metrics");

    private static HealthCheckOptions OptionsFor(string tag) => new()
    {
        Predicate = registration => registration.Tags.Contains(tag),
        ResponseWriter = WriteStatusAsync,
        ResultStatusCodes =
        {
            [HealthStatus.Healthy] = StatusCodes.Status200OK,
            [HealthStatus.Degraded] = StatusCodes.Status200OK,
            [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable
        }
    };

    private static Task WriteStatusAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json";
        report.Entries.TryGetValue("cerbos-authorization", out HealthReportEntry cerbos);
        string? expectedPolicyBundleVersion = cerbos.Data?.GetValueOrDefault(
            "expectedPolicyBundleVersion") as string;
        string? loadedPolicyBundleVersion = cerbos.Data?.GetValueOrDefault(
            "loadedPolicyBundleVersion") as string;
        return context.Response.WriteAsJsonAsync(new
        {
            status = report.Status.ToString(),
            expectedPolicyBundleVersion,
            loadedPolicyBundleVersion
        });
    }
}
