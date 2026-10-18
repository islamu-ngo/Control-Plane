// ABOUTME: Checks canonical OIDC discovery readiness without returning provider details.
// ABOUTME: Bounds every discovery attempt to five seconds and reports only generic health state.

using System.Buffers;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Event.ControlPlane.ServiceDefaults.Health;

internal sealed class OidcDiscoveryHealthCheck(
    IConfiguration configuration,
    IHttpClientFactory httpClientFactory) : IHealthCheck
{
    internal const string HttpClientName = "ControlPlaneOidcDiscovery";
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private const int MaximumDocumentBytes = 32 * 1024;

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var authority = configuration["ApiJwt:Authority"]
            ?? configuration["BlazorOidc:Authority"];
        if (!TryCreateDiscoveryUri(authority, out var authorityUri, out var discoveryUri))
        {
            return Unavailable();
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);

        try
        {
            var client = httpClientFactory.CreateClient(HttpClientName);
            using var response = await client.GetAsync(
                discoveryUri,
                HttpCompletionOption.ResponseHeadersRead,
                timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                return Unavailable();
            }

            if (!IsJson(response.Content.Headers.ContentType?.MediaType)
                || response.Content.Headers.ContentLength > MaximumDocumentBytes)
            {
                return Unavailable();
            }

            byte[] body = await ReadBoundedBodyAsync(response.Content, timeout.Token);
            try
            {
                using var document = JsonDocument.Parse(body, new JsonDocumentOptions
                {
                    AllowTrailingCommas = false,
                    CommentHandling = JsonCommentHandling.Disallow,
                    MaxDepth = 16
                });
                var root = document.RootElement;
                return TryGetAbsoluteUri(root, "issuer", out var issuer)
                    && IsExactAuthority(authorityUri, issuer)
                    && TryGetAbsoluteUri(root, "authorization_endpoint", out var authorizationEndpoint)
                    && IsWithinAuthority(authorityUri, authorizationEndpoint)
                    && TryGetAbsoluteUri(root, "token_endpoint", out var tokenEndpoint)
                    && IsWithinAuthority(authorityUri, tokenEndpoint)
                    && TryGetAbsoluteUri(root, "jwks_uri", out var jwksUri)
                    && IsWithinAuthority(authorityUri, jwksUri)
                        ? HealthCheckResult.Healthy()
                        : Unavailable();
            }
            finally
            {
                CryptographicOperations.ZeroMemory(body);
            }
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return Unavailable();
        }
    }

    private static bool TryCreateDiscoveryUri(
        string? authority,
        out Uri authorityUri,
        out Uri discoveryUri)
    {
        authorityUri = null!;
        discoveryUri = null!;
        if (!Uri.TryCreate(authority, UriKind.Absolute, out var parsed)
            || parsed.Scheme is not ("http" or "https")
            || !string.IsNullOrEmpty(parsed.UserInfo)
            || !string.IsNullOrEmpty(parsed.Query)
            || !string.IsNullOrEmpty(parsed.Fragment))
        {
            return false;
        }

        authorityUri = parsed;
        discoveryUri = new Uri(
            $"{parsed.AbsoluteUri.TrimEnd('/')}/.well-known/openid-configuration",
            UriKind.Absolute);
        return true;
    }

    private static bool TryGetAbsoluteUri(
        JsonElement root,
        string propertyName,
        out Uri uri)
    {
        uri = null!;
        if (!root.TryGetProperty(propertyName, out var value)
            || value.ValueKind != JsonValueKind.String
            || !Uri.TryCreate(value.GetString(), UriKind.Absolute, out var parsed)
            || parsed.Scheme is not ("http" or "https")
            || !string.IsNullOrEmpty(parsed.UserInfo)
            || !string.IsNullOrEmpty(parsed.Fragment))
        {
            return false;
        }

        uri = parsed;
        return true;
    }

    private static bool IsExactAuthority(Uri authority, Uri candidate) =>
        SameOrigin(authority, candidate)
        && string.Equals(
            authority.AbsolutePath.TrimEnd('/'),
            candidate.AbsolutePath.TrimEnd('/'),
            StringComparison.Ordinal)
        && string.IsNullOrEmpty(candidate.Query);

    private static bool IsWithinAuthority(Uri authority, Uri endpoint) =>
        SameOrigin(authority, endpoint)
        && endpoint.AbsolutePath.StartsWith(
            $"{authority.AbsolutePath.TrimEnd('/')}/",
            StringComparison.Ordinal);

    private static bool SameOrigin(Uri authority, Uri candidate) =>
        string.Equals(authority.Scheme, candidate.Scheme, StringComparison.OrdinalIgnoreCase)
        && string.Equals(authority.IdnHost, candidate.IdnHost, StringComparison.OrdinalIgnoreCase)
        && authority.Port == candidate.Port;

    private static bool IsJson(string? mediaType) =>
        string.Equals(mediaType, "application/json", StringComparison.OrdinalIgnoreCase)
        || mediaType?.EndsWith("+json", StringComparison.OrdinalIgnoreCase) == true;

    private static async Task<byte[]> ReadBoundedBodyAsync(
        HttpContent content,
        CancellationToken cancellationToken)
    {
        await using Stream stream = await content.ReadAsStreamAsync(cancellationToken);
        using var output = new MemoryStream();
        byte[] buffer = ArrayPool<byte>.Shared.Rent(8192);
        try
        {
            while (true)
            {
                int read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken);
                if (read == 0)
                {
                    return output.ToArray();
                }

                if (output.Length + read > MaximumDocumentBytes)
                {
                    throw new InvalidDataException("The discovery document exceeded its size limit.");
                }

                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
            ArrayPool<byte>.Shared.Return(buffer);
            if (output.TryGetBuffer(out ArraySegment<byte> written))
            {
                CryptographicOperations.ZeroMemory(written.AsSpan());
            }
        }
    }

    private static HealthCheckResult Unavailable() =>
        HealthCheckResult.Unhealthy("OIDC discovery is unavailable.");
}
