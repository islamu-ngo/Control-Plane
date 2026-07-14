// ABOUTME: Defines the normalized OIDC authority and validates every discovered provider endpoint.
// ABOUTME: Prevents metadata refreshes from redirecting confidential OIDC traffic outside one realm boundary.

using System.Text.Json;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Event.ControlPlane.Blazor.Authentication;

internal sealed class OidcAuthorityBoundary
{
    private readonly Uri _authority;
    private readonly string _pathBoundary;

    private OidcAuthorityBoundary(Uri authority)
    {
        _authority = authority;
        _pathBoundary = authority.AbsolutePath.TrimEnd('/');
        NormalizedAuthority = authority.GetLeftPart(UriPartial.Path).TrimEnd('/');
        MetadataAddress = $"{NormalizedAuthority}/.well-known/openid-configuration";
    }

    internal string NormalizedAuthority { get; }
    internal string MetadataAddress { get; }
    internal bool RequiresHttps => _authority.Scheme == Uri.UriSchemeHttps;

    internal static OidcAuthorityBoundary Create(string value, bool isDevelopment)
    {
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var authority)
            || string.IsNullOrWhiteSpace(authority.Host)
            || !string.IsNullOrEmpty(authority.UserInfo)
            || !string.IsNullOrEmpty(authority.Query)
            || !string.IsNullOrEmpty(authority.Fragment)
            || (authority.Scheme != Uri.UriSchemeHttps
                && !(isDevelopment
                    && authority.Scheme == Uri.UriSchemeHttp
                    && authority.IsLoopback)))
        {
            throw new InvalidOperationException(
                "BlazorOidc:Authority must use HTTPS, except for loopback HTTP in Development.");
        }

        return new OidcAuthorityBoundary(authority);
    }

    internal void ValidateAddress(string fieldName, string? value)
    {
        if (!IsAllowedAddress(value))
        {
            throw new InvalidOperationException(
                $"OIDC discovery field '{fieldName}' is outside the configured authority boundary.");
        }
    }

    internal void ValidateConfiguration(OpenIdConnectConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (!string.Equals(configuration.Issuer, NormalizedAuthority, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "OIDC discovery issuer does not exactly match the configured authority.");
        }

        ValidateOptionalAddress("authorization_endpoint", configuration.AuthorizationEndpoint);
        ValidateOptionalAddress("token_endpoint", configuration.TokenEndpoint);
        ValidateOptionalAddress("userinfo_endpoint", configuration.UserInfoEndpoint);
        ValidateOptionalAddress("end_session_endpoint", configuration.EndSessionEndpoint);
        ValidateOptionalAddress("jwks_uri", configuration.JwksUri);
        ValidateOptionalAddress("active_token_endpoint", configuration.ActiveTokenEndpoint);
        ValidateOptionalAddress(
            "backchannel_authentication_endpoint",
            configuration.BackchannelAuthenticationEndpoint);
        ValidateOptionalAddress("check_session_iframe", configuration.CheckSessionIframe);
        ValidateOptionalAddress("device_authorization_endpoint", configuration.DeviceAuthorizationEndpoint);
        ValidateOptionalAddress("introspection_endpoint", configuration.IntrospectionEndpoint);
        ValidateOptionalAddress(
            "pushed_authorization_request_endpoint",
            configuration.PushedAuthorizationRequestEndpoint);
        ValidateOptionalAddress("registration_endpoint", configuration.RegistrationEndpoint);
        ValidateOptionalAddress("revocation_endpoint", configuration.RevocationEndpoint);

        foreach (var item in configuration.AdditionalData)
        {
            if (!IsEndpointField(item.Key))
            {
                continue;
            }

            var value = item.Value switch
            {
                string text => text,
                JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
                _ => null
            };
            ValidateAddress(item.Key, value);
        }
    }

    internal bool TryCreateEndpoint(string? value, out Uri? endpoint)
    {
        endpoint = null;
        if (!IsAllowedAddress(value))
        {
            return false;
        }

        endpoint = new Uri(value!, UriKind.Absolute);
        return true;
    }

    private bool IsAllowedAddress(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var candidate)
            || !string.IsNullOrEmpty(candidate.UserInfo)
            || !string.IsNullOrEmpty(candidate.Fragment)
            || !string.Equals(candidate.Scheme, _authority.Scheme, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(candidate.IdnHost, _authority.IdnHost, StringComparison.OrdinalIgnoreCase)
            || candidate.Port != _authority.Port)
        {
            return false;
        }

        var candidatePath = candidate.AbsolutePath.TrimEnd('/');
        return _pathBoundary.Length == 0
            || string.Equals(candidatePath, _pathBoundary, StringComparison.Ordinal)
            || candidatePath.StartsWith($"{_pathBoundary}/", StringComparison.Ordinal);
    }

    private void ValidateOptionalAddress(string fieldName, string? value)
    {
        if (value is not null)
        {
            ValidateAddress(fieldName, value);
        }
    }

    private static bool IsEndpointField(string name) =>
        name.EndsWith("_endpoint", StringComparison.Ordinal)
        || name.EndsWith("_uri", StringComparison.Ordinal)
        || string.Equals(name, "check_session_iframe", StringComparison.Ordinal);
}

internal sealed class ValidatingOpenIdConnectConfigurationRetriever(
    OidcAuthorityBoundary boundary) : IConfigurationRetriever<OpenIdConnectConfiguration>
{
    public async Task<OpenIdConnectConfiguration> GetConfigurationAsync(
        string address,
        IDocumentRetriever retriever,
        CancellationToken cancel)
    {
        var configuration = await OpenIdConnectConfigurationRetriever.GetAsync(
            address,
            retriever,
            cancel);
        boundary.ValidateConfiguration(configuration);
        return configuration;
    }
}

internal sealed class BoundaryDocumentRetriever(
    IDocumentRetriever inner,
    OidcAuthorityBoundary boundary) : IDocumentRetriever
{
    public Task<string> GetDocumentAsync(string address, CancellationToken cancel)
    {
        boundary.ValidateAddress("metadata_or_jwks_address", address);
        return inner.GetDocumentAsync(address, cancel);
    }
}

internal sealed class ValidatingOpenIdConnectConfigurationManager(
    IConfigurationManager<OpenIdConnectConfiguration> inner,
    OidcAuthorityBoundary boundary) : IConfigurationManager<OpenIdConnectConfiguration>
{
    public async Task<OpenIdConnectConfiguration> GetConfigurationAsync(
        CancellationToken cancellationToken)
    {
        var configuration = await inner.GetConfigurationAsync(cancellationToken);
        boundary.ValidateConfiguration(configuration);
        return configuration;
    }

    public void RequestRefresh() => inner.RequestRefresh();
}
