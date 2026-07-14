// ABOUTME: Defines bounded server-side transport settings for outbound Coolify API calls.
// ABOUTME: Keeps connector tokens out of configuration while making insecure local HTTP explicit.

namespace Event.ControlPlane.Infrastructure.Coolify;

public sealed class CoolifyOptions
{
    public const string SectionName = "Coolify";

    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(15);

    public TimeSpan MaximumRateLimitDelay { get; set; } = TimeSpan.FromSeconds(5);

    public int MaximumResponseBytes { get; set; } = 1_048_576;

    public int MaximumDiscoveryItems { get; set; } = 1_000;

    public bool AllowInsecureLocalHttp { get; set; }
}
