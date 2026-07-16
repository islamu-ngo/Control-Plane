// ABOUTME: Labels bounded outbound telemetry for partner callback requests.
// ABOUTME: Reuses the shared provider transport instrumentation without exposing request details.

namespace Event.ControlPlane.Infrastructure.Observability;

internal sealed class CallbackProviderTelemetryHandler()
    : ProviderTelemetryHandler("partner-callback");
