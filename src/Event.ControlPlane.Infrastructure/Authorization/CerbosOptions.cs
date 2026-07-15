// ABOUTME: Defines bounded configuration for the sole runtime Cerbos policy decision client.
// ABOUTME: Keeps endpoint and request limits explicit without exposing provider settings to Application.

namespace Event.ControlPlane.Infrastructure.Authorization;

public sealed class CerbosOptions
{
    public const string SectionName = "Cerbos";

    public string Endpoint { get; set; } = string.Empty;
    public string PolicyBundleVersion { get; set; } = string.Empty;
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(2);
    public int MaximumBatchSize { get; set; } = 100;
}
