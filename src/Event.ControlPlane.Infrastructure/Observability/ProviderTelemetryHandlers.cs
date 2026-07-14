// ABOUTME: Instruments outbound provider transports with bounded provider, method, and outcome dimensions.
// ABOUTME: Excludes request URLs, resource identifiers, headers, bodies, credentials, and tenant labels.

using System.Diagnostics;
using Event.ControlPlane.Application.Observability;

namespace Event.ControlPlane.Infrastructure.Observability;

internal abstract class ProviderTelemetryHandler(string provider) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var startedAt = Stopwatch.GetTimestamp();
        var method = request.Method.Method;
        using var activity = ControlPlaneTelemetry.StartActivity("provider.request");
        activity?.SetTag("provider", provider);
        activity?.SetTag("http.method", method);
        try
        {
            var response = await base.SendAsync(request, cancellationToken);
            var outcome = $"http-{(int)response.StatusCode / 100}xx";
            activity?.SetTag("outcome", outcome);
            activity?.SetStatus(response.IsSuccessStatusCode ? ActivityStatusCode.Ok : ActivityStatusCode.Error);
            ControlPlaneTelemetry.RecordProvider(
                provider,
                method,
                outcome,
                Stopwatch.GetElapsedTime(startedAt));
            return response;
        }
        catch (OperationCanceledException)
        {
            activity?.SetTag("outcome", "cancelled");
            activity?.SetStatus(ActivityStatusCode.Error);
            ControlPlaneTelemetry.RecordProvider(
                provider,
                method,
                "cancelled",
                Stopwatch.GetElapsedTime(startedAt));
            throw;
        }
        catch
        {
            activity?.SetTag("outcome", "failed");
            activity?.SetStatus(ActivityStatusCode.Error);
            ControlPlaneTelemetry.RecordProvider(
                provider,
                method,
                "failed",
                Stopwatch.GetElapsedTime(startedAt));
            throw;
        }
    }
}

internal sealed class CoolifyProviderTelemetryHandler() : ProviderTelemetryHandler("coolify");

internal sealed class EventManagementProviderTelemetryHandler()
    : ProviderTelemetryHandler("event-management");

internal sealed class CallbackProviderTelemetryHandler()
    : ProviderTelemetryHandler("partner-callback");
