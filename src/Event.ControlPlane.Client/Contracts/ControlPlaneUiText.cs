// ABOUTME: Produces bounded operator-facing messages for stable fleet-shell failure states.
// ABOUTME: Maps denied, stale, session, rate-limit, and unavailable results without provider detail leakage.

namespace Event.ControlPlane.Client.Contracts;

public static class ControlPlaneUiText
{
    private const int MaximumMessageLength = 500;

    public static string Problem<T>(ControlPlaneResult<T>? result, string fallback) =>
        result?.Kind switch
        {
            ControlPlaneResultKind.Unauthenticated => "Your session is no longer available. Reload and sign in again.",
            ControlPlaneResultKind.Forbidden => "Access to this control-plane resource is denied.",
            ControlPlaneResultKind.Conflict => "This resource changed. Refresh it before trying the action again.",
            ControlPlaneResultKind.RateLimited => "The request limit was reached. Wait before trying again.",
            ControlPlaneResultKind.Unavailable => "The requested control-plane service is temporarily unavailable.",
            _ => Bounded(result?.Problem?.Message, fallback)
        };

    public static string Bounded(string? message, string fallback)
    {
        var value = string.IsNullOrWhiteSpace(message) ? fallback : message.Trim();
        return value.Length <= MaximumMessageLength
            ? value
            : string.Concat(value.AsSpan(0, MaximumMessageLength - 3), "...");
    }
}
