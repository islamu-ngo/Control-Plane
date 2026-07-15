// ABOUTME: Binds only the canonical confidential OIDC settings owned by the private Blazor host.
// ABOUTME: Identifies incomplete deployments without accepting legacy Event or secret-provider aliases.

using Microsoft.Extensions.Configuration;

namespace Event.ControlPlane.Blazor.Authentication;

public sealed class BlazorOidcOptions
{
    public const string SectionName = "BlazorOidc";
    public const string CanonicalClientId = "islamu-event-control-plane";
    public const string CanonicalAuthorityPath = "/realms/ISLAMU-Control-Plane-Admin";

    public string? Authority { get; init; }
    public string? ClientId { get; init; }
    public string? ClientSecret { get; init; }
    public string CallbackPath { get; init; } = "/signin-oidc";
    public string SignedOutCallbackPath { get; init; } = "/signout-callback-oidc";

    public bool IsConfigured => MissingRequiredKeys.Count == 0;

    public IReadOnlyList<string> MissingRequiredKeys
    {
        get
        {
            var missing = new List<string>(3);
            AddIfBlank(missing, nameof(Authority), Authority);
            AddIfBlank(missing, nameof(ClientId), ClientId);
            AddIfBlank(missing, nameof(ClientSecret), ClientSecret);
            return missing;
        }
    }

    public static BlazorOidcOptions FromConfiguration(IConfiguration configuration) =>
        configuration.GetSection(SectionName).Get<BlazorOidcOptions>() ?? new BlazorOidcOptions();

    public void Validate()
    {
        if (!string.Equals(ClientId, CanonicalClientId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"{SectionName}:ClientId must be {CanonicalClientId}.");
        }

        if (!Uri.TryCreate(Authority, UriKind.Absolute, out var authority)
            || authority.AbsolutePath != CanonicalAuthorityPath
            || ClientSecret!.Length is < 16 or > 2048
            || !string.Equals(ClientSecret, ClientSecret.Trim(), StringComparison.Ordinal)
            || CallbackPath != "/signin-oidc"
            || SignedOutCallbackPath != "/signout-callback-oidc")
        {
            throw new InvalidOperationException($"{SectionName} configuration does not match the confidential BFF contract.");
        }
    }

    private static void AddIfBlank(ICollection<string> missing, string name, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            missing.Add($"{SectionName}:{name}");
        }
    }
}
