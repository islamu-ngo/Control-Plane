// ABOUTME: Validates production host and reverse-proxy trust inputs before any listener starts.
// ABOUTME: Accepts only exact DNS hosts and bounded private or loopback proxy addresses and networks.

using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Event.ControlPlane.ServiceDefaults;

public static class ControlPlaneProductionConfiguration
{
    public static void ValidateProxyBoundary(
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);
        if (!environment.IsProduction())
        {
            return;
        }

        string[] allowedHosts = SplitHosts(configuration["AllowedHosts"]);
        string[] forwardedHosts = Values(configuration, "ForwardedHeaders:AllowedHosts");
        string[] knownProxies = Values(configuration, "ForwardedHeaders:KnownProxies");
        string[] knownNetworks = Values(configuration, "ForwardedHeaders:KnownNetworks");
        if (allowedHosts.Length == 0
            || forwardedHosts.Length == 0
            || knownProxies.Length + knownNetworks.Length == 0)
        {
            throw new InvalidOperationException(
                "Production host filtering and forwarded-header trust must be configured explicitly.");
        }

        ValidateHosts(allowedHosts, "AllowedHosts");
        ValidateHosts(forwardedHosts, "ForwardedHeaders:AllowedHosts");
        var allowed = allowedHosts.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (forwardedHosts.Any(host => !allowed.Contains(host)))
        {
            throw new InvalidOperationException(
                "Every forwarded host must also be present in AllowedHosts.");
        }

        ValidateProxies(knownProxies);
        ValidateNetworks(knownNetworks);
    }

    private static void ValidateHosts(IReadOnlyCollection<string> values, string key)
    {
        EnsureUnique(values, key, StringComparer.OrdinalIgnoreCase);
        if (values.Any(value => value.Length > 253
                || value.EndsWith(".", StringComparison.Ordinal)
                || value.Contains('*')
                || value.Any(character => !char.IsAscii(character))
                || value.All(character => char.IsAsciiDigit(character) || character == '.')
                || Uri.CheckHostName(value) != UriHostNameType.Dns))
        {
            throw new InvalidOperationException(
                $"{key} must contain only exact ASCII DNS hosts without wildcards, schemes, ports, or paths.");
        }
    }

    private static void ValidateProxies(IReadOnlyCollection<string> values)
    {
        var normalized = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string value in values)
        {
            if (!IPAddress.TryParse(value, out var address)
                || address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
                    && !string.Equals(value, address.ToString(), StringComparison.Ordinal)
                || !IsPrivateOrLoopback(address))
            {
                throw new InvalidOperationException(
                    "ForwardedHeaders:KnownProxies must contain only canonical private or loopback IP addresses.");
            }

            if (!normalized.Add(address.ToString()))
            {
                throw new InvalidOperationException(
                    "ForwardedHeaders:KnownProxies must not contain duplicates.");
            }
        }
    }

    private static void ValidateNetworks(IReadOnlyCollection<string> values)
    {
        var normalized = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string value in values)
        {
            if (!System.Net.IPNetwork.TryParse(value, out var network)
                || network.BaseAddress.IsIPv4MappedToIPv6
                || network.BaseAddress.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
                    && !string.Equals(value, network.ToString(), StringComparison.Ordinal)
                || network.BaseAddress.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
                    && network.PrefixLength < 16
                || network.BaseAddress.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6
                    && network.PrefixLength < 64
                || !IsPrivateOrLoopback(network.BaseAddress))
            {
                throw new InvalidOperationException(
                    "ForwardedHeaders:KnownNetworks must contain only canonical private IPv4 /16-or-narrower or ULA IPv6 /64-or-narrower networks.");
            }

            if (!normalized.Add(network.ToString()))
            {
                throw new InvalidOperationException(
                    "ForwardedHeaders:KnownNetworks must not contain duplicates.");
            }
        }
    }

    private static bool IsPrivateOrLoopback(IPAddress address)
    {
        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        byte[] bytes = address.GetAddressBytes();
        return bytes.Length == 4
            ? bytes[0] == 10
                || bytes[0] == 172 && bytes[1] is >= 16 and <= 31
                || bytes[0] == 192 && bytes[1] == 168
            : bytes.Length == 16 && (bytes[0] & 0xfe) == 0xfc;
    }

    private static void EnsureUnique(
        IReadOnlyCollection<string> values,
        string key,
        IEqualityComparer<string> comparer)
    {
        if (values.Distinct(comparer).Count() != values.Count)
        {
            throw new InvalidOperationException($"{key} must not contain duplicates.");
        }
    }

    private static string[] SplitHosts(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        string[] values = value.Split(';', StringSplitOptions.TrimEntries);
        if (values.Any(string.IsNullOrWhiteSpace))
        {
            throw new InvalidOperationException("AllowedHosts contains an empty value.");
        }

        return values;
    }

    private static string[] Values(IConfiguration configuration, string path)
    {
        IConfigurationSection[] children = configuration.GetSection(path).GetChildren().ToArray();
        if (children.Any(child => string.IsNullOrWhiteSpace(child.Value)))
        {
            throw new InvalidOperationException($"{path} contains an empty or non-scalar value.");
        }

        return children.Select(child => child.Value!.Trim()).ToArray();
    }
}
