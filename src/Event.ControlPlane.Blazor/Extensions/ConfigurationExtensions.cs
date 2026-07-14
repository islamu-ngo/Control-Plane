// ABOUTME: Reads and validates the canonical private Control Plane API base address.
// ABOUTME: Rejects missing or non-HTTP destinations without accepting legacy configuration aliases.

using Microsoft.Extensions.Configuration;

namespace Event.ControlPlane.Blazor.Extensions;

public static class ConfigurationExtensions
{
    public static Uri GetControlPlaneApiBaseUri(this IConfiguration configuration)
    {
        var value = configuration["ControlPlaneApi:BaseUrl"];
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException(
                "ControlPlaneApi:BaseUrl must be an absolute HTTP or HTTPS URI.");
        }

        return uri;
    }
}
