// ABOUTME: Normalizes a configured Coolify endpoint into distinct health and authenticated API addresses.
// ABOUTME: Rejects ambiguous paths, URL credentials, and insecure non-local origins before sending tokens.

namespace Event.ControlPlane.Infrastructure.Coolify;

internal sealed record CoolifyEndpoint(Uri Origin, Uri ApiBaseAddress, Uri HealthAddress)
{
    public static bool TryCreate(Uri value, bool allowInsecureLocalHttp, out CoolifyEndpoint? endpoint)
    {
        endpoint = null;
        if (!value.IsAbsoluteUri
            || !string.IsNullOrEmpty(value.UserInfo)
            || !string.IsNullOrEmpty(value.Query)
            || !string.IsNullOrEmpty(value.Fragment)
            || (value.Scheme != Uri.UriSchemeHttps && value.Scheme != Uri.UriSchemeHttp))
        {
            return false;
        }

        var path = value.AbsolutePath.TrimEnd('/');
        if (path.Length > 0 && !path.Equals("/api/v1", StringComparison.Ordinal))
        {
            return false;
        }

        if (value.Scheme == Uri.UriSchemeHttp
            && (!allowInsecureLocalHttp || !value.IsLoopback))
        {
            return false;
        }

        var originBuilder = new UriBuilder(value)
        {
            Path = "/",
            Query = string.Empty,
            Fragment = string.Empty
        };
        var origin = originBuilder.Uri;
        endpoint = new CoolifyEndpoint(
            origin,
            new Uri(origin, "api/v1/"),
            new Uri(origin, "api/health"));
        return true;
    }
}
