// ABOUTME: Loads the single bounded read-only deployment-secrets JSON file into server configuration.
// ABOUTME: Rejects malformed structure without including file paths or secret values in diagnostics.

using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace Event.ControlPlane.Infrastructure.Provisioning;

public static class ControlPlaneDeploymentSecretsConfiguration
{
    private const int MaximumFileBytes = 262_144;
    private const int MaximumValueCharacters = 65_536;

    public static ConfigurationManager AddControlPlaneDeploymentSecrets(
        this ConfigurationManager configuration,
        bool required)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        IConfigurationSection deploymentSecrets = configuration.GetSection("DeploymentSecrets");
        if (deploymentSecrets.Value is not null
            || deploymentSecrets.GetChildren().Any(child =>
                !child.Key.Equals("File", StringComparison.OrdinalIgnoreCase)
                || child.GetChildren().Any()))
        {
            throw InvalidConfiguration();
        }

        string? path = configuration["DeploymentSecrets:File"];
        if (string.IsNullOrWhiteSpace(path))
        {
            if (required)
            {
                throw InvalidConfiguration();
            }

            return configuration;
        }

        if (!Path.IsPathFullyQualified(path))
        {
            throw InvalidConfiguration();
        }

        byte[]? payload = null;
        try
        {
            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 16_384,
                FileOptions.SequentialScan);
            if (stream.Length is < 2 or > MaximumFileBytes)
            {
                throw InvalidConfiguration();
            }

            payload = new byte[stream.Length];
            stream.ReadExactly(payload);
            using var document = JsonDocument.Parse(payload, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 8
            });
            ValidateDocument(document.RootElement);
            using var source = new MemoryStream(payload, writable: false);
            configuration.AddJsonStream(source);
            return configuration;
        }
        catch (Exception exception) when (exception is
            IOException or
            UnauthorizedAccessException or
            JsonException)
        {
            throw InvalidConfiguration();
        }
        finally
        {
            if (payload is not null)
            {
                CryptographicOperations.ZeroMemory(payload);
            }
        }
    }

    private static void ValidateDocument(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw InvalidConfiguration();
        }

        JsonProperty[] rootProperties = root.EnumerateObject().ToArray();
        if (rootProperties.Length != 1
            || !rootProperties[0].NameEquals("DeploymentSecrets")
            || rootProperties[0].Value.ValueKind != JsonValueKind.Object
            || !rootProperties[0].Value.EnumerateObject().Any())
        {
            throw InvalidConfiguration();
        }

        ValidateObject(rootProperties[0].Value);
    }

    private static void ValidateObject(JsonElement value)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonProperty property in value.EnumerateObject())
        {
            if (!IsSafeName(property.Name) || !names.Add(property.Name))
            {
                throw InvalidConfiguration();
            }

            if (property.Value.ValueKind == JsonValueKind.Object)
            {
                if (!property.Value.EnumerateObject().Any())
                {
                    throw InvalidConfiguration();
                }

                ValidateObject(property.Value);
            }
            else if (property.Value.ValueKind != JsonValueKind.String
                || property.Value.GetString() is not { Length: <= MaximumValueCharacters })
            {
                throw InvalidConfiguration();
            }
        }
    }

    private static bool IsSafeName(string value) =>
        value.Length is >= 1 and <= 100
        && value.All(character =>
            char.IsAsciiLetterOrDigit(character) || character is '_' or '-');

    private static InvalidOperationException InvalidConfiguration() =>
        new("DeploymentSecrets:File must contain one bounded DeploymentSecrets JSON object with string leaves.");
}
