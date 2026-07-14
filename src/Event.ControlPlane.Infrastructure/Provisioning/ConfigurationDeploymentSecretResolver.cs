// ABOUTME: Resolves opaque deployment secret references from server-only configuration JSON objects.
// ABOUTME: Keeps secret values transient and rejects unbounded, malformed, or browser-controlled configuration keys.

using System.Collections.ObjectModel;
using System.Text.Json;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Infrastructure;
using Microsoft.Extensions.Configuration;

namespace Event.ControlPlane.Infrastructure.Provisioning;

internal sealed class ConfigurationDeploymentSecretResolver(IConfiguration configuration)
    : IDeploymentSecretResolver
{
    public Task<CommandResult<IReadOnlyDictionary<string, string>>> ResolveAsync(
        string reference,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!TryGetConfigurationKey(reference, out var key))
        {
            return Task.FromResult(Failed(
                "deployment_secret_reference_invalid",
                "The deployment secret reference is invalid."));
        }

        var payload = configuration[key!];
        if (string.IsNullOrWhiteSpace(payload) || payload.Length > 262_144)
        {
            return Task.FromResult(Failed(
                "deployment_secret_unavailable",
                "A required deployment secret is unavailable."));
        }

        try
        {
            using var document = JsonDocument.Parse(payload);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return Task.FromResult(InvalidPayload());
            }

            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (values.Count >= 32
                    || property.Name.Length is < 1 or > 100
                    || property.Name.Any(character =>
                        !(char.IsAsciiLetterOrDigit(character) || character is '_' or '-'))
                    || property.Value.ValueKind != JsonValueKind.String)
                {
                    return Task.FromResult(InvalidPayload());
                }

                var value = property.Value.GetString();
                if (value is null || value.Length > 65_536 || !values.TryAdd(property.Name, value))
                {
                    return Task.FromResult(InvalidPayload());
                }
            }

            return Task.FromResult(values.Count == 0
                ? InvalidPayload()
                : CommandResult<IReadOnlyDictionary<string, string>>.Succeeded(
                    new ReadOnlyDictionary<string, string>(values)));
        }
        catch (JsonException)
        {
            return Task.FromResult(InvalidPayload());
        }
    }

    private static bool TryGetConfigurationKey(string reference, out string? key)
    {
        key = null;
        if (!Uri.TryCreate(reference, UriKind.Absolute, out var uri)
            || !uri.Scheme.Equals("secret", StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(uri.Host)
            || uri.Host.Length > 100
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment)
            || !string.IsNullOrEmpty(uri.UserInfo))
        {
            return false;
        }

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length is < 1 or > 5
            || segments.Append(uri.Host).Any(segment =>
                segment.Length is < 1 or > 100
                || segment.Any(character =>
                    !(char.IsAsciiLetterOrDigit(character) || character is '-' or '_'))))
        {
            return false;
        }

        key = $"DeploymentSecrets:{uri.Host}:{string.Join(':', segments)}";
        return true;
    }

    private static CommandResult<IReadOnlyDictionary<string, string>> InvalidPayload() =>
        Failed(
            "deployment_secret_payload_invalid",
            "A required deployment secret has an invalid payload.");

    private static CommandResult<IReadOnlyDictionary<string, string>> Failed(
        string code,
        string message) =>
        CommandResult<IReadOnlyDictionary<string, string>>.Failed(new ApplicationError(
            code,
            ApplicationErrorCategory.Dependency,
            message));
}
