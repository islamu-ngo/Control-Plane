// ABOUTME: Normalizes authentication return targets to strict application-local paths.
// ABOUTME: Rejects absolute, network-path, backslash, control-character, and non-rooted inputs.

using Microsoft.AspNetCore.Http.HttpResults;

namespace Event.ControlPlane.Blazor.Authentication;

public static class ReturnUrlNormalizer
{
    public static string Normalize(string? value)
    {
        if (string.IsNullOrEmpty(value)
            || value[0] != '/'
            || value.StartsWith("//", StringComparison.Ordinal)
            || value.Contains('\\')
            || value.Any(char.IsControl)
            || !RedirectHttpResult.IsLocalUrl(value))
        {
            return "/";
        }

        return value;
    }
}
