// ABOUTME: Labels bounded outbound telemetry for Event Management provider requests.
// ABOUTME: Reuses the shared provider transport instrumentation without exposing request details.

namespace Event.ControlPlane.Infrastructure.Observability;

internal sealed class EventManagementProviderTelemetryHandler()
    : ProviderTelemetryHandler("event-management");
