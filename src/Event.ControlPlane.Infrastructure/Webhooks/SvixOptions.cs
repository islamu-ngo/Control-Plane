// ABOUTME: Defines bounded Svix transport configuration without exposing provider credentials.
// ABOUTME: Keeps endpoint, timeout, and response limits separate from protected auth-token storage.

namespace Event.ControlPlane.Infrastructure.Webhooks;

internal sealed class SvixOptions
{
    public const string SectionName = "Svix";

    public string Endpoint { get; init; } = string.Empty;

    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(10);

    public int MaximumResponseBytes { get; init; } = 4_096;

    public bool AllowInsecureLocalHttp { get; init; }
}
