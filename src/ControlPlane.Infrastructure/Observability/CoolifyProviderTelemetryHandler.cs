// ABOUTME: Labels bounded outbound telemetry for Coolify provider requests.
// ABOUTME: Reuses the shared provider transport instrumentation without exposing request details.

namespace ControlPlane.Infrastructure.Observability;

internal sealed class CoolifyProviderTelemetryHandler() : ProviderTelemetryHandler("coolify");
