// ABOUTME: Provides HAL link helpers for shared control-plane resources.
// ABOUTME: Validates exact server affordances without turning the client into an authorizer.

namespace Event.ControlPlane.Client.Contracts;

public static class ControlPlaneHal
{
    public static readonly IReadOnlyDictionary<string, ControlPlaneHalLink> EmptyLinks =
        new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal);

    public static bool HasLink(
        IReadOnlyDictionary<string, ControlPlaneHalLink>? links,
        string relation,
        string method,
        string href,
        bool templated = false)
    {
        if (links is null
            || string.IsNullOrWhiteSpace(relation)
            || string.IsNullOrWhiteSpace(method)
            || !IsRepositoryRelativeApiTarget(href))
        {
            return false;
        }

        KeyValuePair<string, ControlPlaneHalLink>[] matches = links
            .Where(candidate => StringComparer.OrdinalIgnoreCase.Equals(candidate.Key, relation))
            .Take(2)
            .ToArray();
        if (matches.Length != 1
            || !StringComparer.Ordinal.Equals(matches[0].Key, relation))
        {
            return false;
        }

        ControlPlaneHalLink link = matches[0].Value;
        return link is not null
            && IsRepositoryRelativeApiTarget(link.Href)
            && StringComparer.Ordinal.Equals(link.Method, method)
            && StringComparer.Ordinal.Equals(link.Href, href)
            && link.Templated.GetValueOrDefault() == templated;
    }

    public static bool HasLink(
        IReadOnlyDictionary<string, ControlPlaneHalLink>? links,
        ControlPlaneHalTarget target) =>
        HasLink(links, target.Relation, target.Method, target.Href, target.Templated);

    public static bool HasLink(
        IControlPlaneHalResource? resource,
        string relation,
        string method,
        string href,
        bool templated = false) =>
        HasLink(resource?.Links, relation, method, href, templated);

    public static bool HasLink(IControlPlaneHalResource? resource, ControlPlaneHalTarget target) =>
        HasLink(resource?.Links, target);

    public static Task<ControlPlaneResult<T>?> DispatchAsync<T>(
        IControlPlaneHalResource? resource,
        ControlPlaneHalTarget target,
        bool busy,
        Func<Task<ControlPlaneResult<T>>> dispatch) =>
        DispatchAsync(
            resource,
            target.Relation,
            target.Method,
            target.Href,
            busy,
            dispatch,
            target.Templated);

    public static async Task<ControlPlaneResult<T>?> DispatchAsync<T>(
        IControlPlaneHalResource? resource,
        string relation,
        string method,
        string href,
        bool busy,
        Func<Task<ControlPlaneResult<T>>> dispatch,
        bool templated = false)
    {
        ArgumentNullException.ThrowIfNull(dispatch);
        if (busy || !HasLink(resource, relation, method, href, templated))
        {
            return null;
        }

        return await dispatch();
    }

    private static bool IsRepositoryRelativeApiTarget(string href)
    {
        if (string.IsNullOrWhiteSpace(href)
            || !href.StartsWith("/api/", StringComparison.Ordinal)
            || href.Contains('\\')
            || href.Contains('?')
            || href.Contains('#')
            || href.Contains("//", StringComparison.Ordinal))
        {
            return false;
        }

        string decoded;
        try
        {
            decoded = Uri.UnescapeDataString(href);
        }
        catch (UriFormatException)
        {
            return false;
        }

        return !decoded.Contains('\\')
            && !decoded.Split('/').Any(segment => segment is "." or "..");
    }
}

public sealed record ControlPlaneHalTarget(
    string Relation,
    string Method,
    string Href,
    bool Templated = false);
