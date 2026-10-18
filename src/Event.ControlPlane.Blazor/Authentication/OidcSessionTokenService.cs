// ABOUTME: Refreshes and revokes confidential OIDC tokens inside the persisted opaque BFF session boundary.
// ABOUTME: Serializes rotation across replicas, bounds provider responses, and logs correlation identifiers only.

using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Event.ControlPlane.Blazor.Authentication;

public sealed class OidcSessionTokenService
{
    internal const string HttpClientName = "ControlPlaneOidcTokenBackchannel";
    private const int MaximumJsonBytes = 32 * 1024;
    private const int MaximumRevocationBytes = 4 * 1024;
    private const int MaximumAccessTokenLifetimeSeconds = 24 * 60 * 60;
    private static readonly TimeSpan RefreshSkew = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan RefreshLockTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan BackchannelTimeout = TimeSpan.FromSeconds(5);
    private readonly ProtectedTicketStore _ticketStore;
    private readonly BlazorOidcOptions _oidc;
    private readonly OidcAuthorityBoundary? _authorityBoundary;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<OidcSessionTokenService> _logger;

    internal OidcSessionTokenService(
        ProtectedTicketStore ticketStore,
        BlazorOidcOptions oidc,
        OidcAuthorityBoundary? authorityBoundary,
        IHttpClientFactory httpClientFactory,
        ILogger<OidcSessionTokenService> logger)
    {
        _ticketStore = ticketStore;
        _oidc = oidc;
        _authorityBoundary = authorityBoundary;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    internal async Task<string?> GetAccessTokenAsync(
        AuthenticationTicket ticket,
        string correlationId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        if (TryGetUsableAccessToken(ticket.Properties, RefreshSkew, out var accessToken))
        {
            return accessToken;
        }

        if (!ProtectedTicketStore.TryGetSessionKey(ticket, out var sessionKey))
        {
            return null;
        }

        return await GetStoredAccessTokenAsync(
            sessionKey,
            expectedSubject: null,
            correlationId,
            requireProviderValidation: false,
            cancellationToken);
    }

    internal Task<string?> GetProviderValidatedAccessTokenAsync(
        AuthenticationTicket ticket,
        string correlationId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        return ProtectedTicketStore.TryGetSessionKey(ticket, out var sessionKey)
            ? GetStoredAccessTokenAsync(
                sessionKey,
                expectedSubject: null,
                correlationId,
                requireProviderValidation: true,
                cancellationToken)
            : Task.FromResult<string?>(null);
    }

    internal Task<string?> GetAccessTokenAsync(
        CircuitSessionReference session,
        CancellationToken cancellationToken) =>
        session.IsValid
            ? GetStoredAccessTokenAsync(
                session.SessionKey,
                session.Subject,
                session.CircuitId,
                requireProviderValidation: false,
                cancellationToken)
            : Task.FromResult<string?>(null);

    private async Task<string?> GetStoredAccessTokenAsync(
        string sessionKey,
        string? expectedSubject,
        string correlationId,
        bool requireProviderValidation,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var lease = await _ticketStore.TryAcquireLeaseAsync(
                sessionKey,
                RefreshLockTimeout,
                cancellationToken);
            if (lease is null)
            {
                LogFailure(correlationId);
                return null;
            }

            var current = await _ticketStore.RetrieveForUpdateAsync(sessionKey, lease, cancellationToken);
            if (current is null
                || expectedSubject is not null
                && !string.Equals(
                    current.Principal.FindFirst("sub")?.Value,
                    expectedSubject,
                    StringComparison.Ordinal))
            {
                return null;
            }

            ProviderMetadata? metadata = null;
            if (requireProviderValidation)
            {
                metadata = await GetProviderMetadataAsync(correlationId, cancellationToken);
                if (metadata is null)
                {
                    return null;
                }
            }

            if (TryGetUsableAccessToken(current.Properties, RefreshSkew, out var accessToken))
            {
                return accessToken;
            }

            if (!ProtectedTicketStore.TryGetSessionVersion(current, out var expectedVersion)
                || string.IsNullOrWhiteSpace(current.Properties.GetTokenValue("refresh_token")))
            {
                await _ticketStore.DeleteSessionAsync(sessionKey, lease, cancellationToken);
                LogFailure(correlationId);
                return null;
            }

            metadata ??= await GetProviderMetadataAsync(correlationId, cancellationToken);
            if (metadata?.TokenEndpoint is null)
            {
                return null;
            }

            var refreshResult = await RefreshAsync(
                metadata.TokenEndpoint,
                current.Properties.GetTokenValue("refresh_token")!,
                correlationId,
                cancellationToken);
            if (refreshResult.Disposition == RefreshDisposition.TransientFailure)
            {
                return null;
            }

            if (refreshResult.Disposition == RefreshDisposition.InvalidSession
                || refreshResult.Payload is null)
            {
                await _ticketStore.DeleteSessionAsync(sessionKey, lease, cancellationToken);
                LogFailure(correlationId);
                return null;
            }

            ReplaceTokens(current.Properties, refreshResult.Payload);
            var replacement = new AuthenticationTicket(
                current.Principal,
                current.Properties,
                current.AuthenticationScheme);
            if (!await _ticketStore.TryReplaceAsync(
                    sessionKey,
                    expectedVersion,
                    replacement,
                    lease,
                    cancellationToken))
            {
                LogFailure(correlationId);
                return null;
            }

            return refreshResult.Payload.AccessToken;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            LogFailure(correlationId);
            return null;
        }
    }

    internal async Task RevokeRefreshTokenAsync(
        AuthenticationTicket? ticket,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var refreshToken = ticket?.Properties.GetTokenValue("refresh_token");
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return;
        }

        var metadata = await GetProviderMetadataAsync(correlationId, cancellationToken);
        if (metadata?.RevocationEndpoint is null)
        {
            return;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, metadata.RevocationEndpoint)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["token"] = refreshToken,
                ["token_type_hint"] = "refresh_token",
                ["client_id"] = _oidc.ClientId!.Trim(),
                ["client_secret"] = _oidc.ClientSecret!.Trim()
            })
        };

        try
        {
            using var timeout = CreateBackchannelTimeout(cancellationToken);
            using var response = await SendAsync(request, timeout.Token);
            if (response.Content.Headers.ContentLength > MaximumRevocationBytes)
            {
                LogFailure(correlationId);
                return;
            }

            var responseBody = await ReadBoundedBodyAsync(response, MaximumRevocationBytes, timeout.Token);
            if (responseBody is not null)
            {
                CryptographicOperations.ZeroMemory(responseBody);
            }
            if (!response.IsSuccessStatusCode)
            {
                LogFailure(correlationId);
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            LogFailure(correlationId);
        }
    }

    private async Task<RefreshResult> RefreshAsync(
        Uri tokenEndpoint,
        string refreshToken,
        string correlationId,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, tokenEndpoint)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refreshToken,
                ["client_id"] = _oidc.ClientId!.Trim(),
                ["client_secret"] = _oidc.ClientSecret!.Trim()
            })
        };

        try
        {
            using var timeout = CreateBackchannelTimeout(cancellationToken);
            using var response = await SendAsync(request, timeout.Token);
            if (response.IsSuccessStatusCode && !HasOAuthJsonContentType(response))
            {
                return RefreshResult.InvalidSession;
            }

            if (response.Content.Headers.ContentLength > MaximumJsonBytes)
            {
                return response.IsSuccessStatusCode
                    ? RefreshResult.InvalidSession
                    : RefreshResult.TransientFailure;
            }

            var body = await ReadBoundedBodyAsync(response, MaximumJsonBytes, timeout.Token);
            if (body is null)
            {
                return response.IsSuccessStatusCode
                    ? RefreshResult.InvalidSession
                    : RefreshResult.TransientFailure;
            }

            try
            {
                if (!response.IsSuccessStatusCode)
                {
                    return response.StatusCode == HttpStatusCode.BadRequest
                        && IsExplicitInvalidGrant(body)
                            ? RefreshResult.InvalidSession
                            : RefreshResult.TransientFailure;
                }

                return TryParseTokenResponse(body, out var payload)
                    ? new RefreshResult(RefreshDisposition.Success, payload)
                    : RefreshResult.InvalidSession;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(body);
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            LogFailure(correlationId);
            return RefreshResult.TransientFailure;
        }
    }

    private async Task<ProviderMetadata?> GetProviderMetadataAsync(
        string correlationId,
        CancellationToken cancellationToken)
    {
        if (!_oidc.IsConfigured || _authorityBoundary is null)
        {
            return null;
        }

        var discoveryEndpoint = new Uri(_authorityBoundary.MetadataAddress, UriKind.Absolute);
        using var request = new HttpRequestMessage(HttpMethod.Get, discoveryEndpoint);
        try
        {
            using var timeout = CreateBackchannelTimeout(cancellationToken);
            using var response = await SendAsync(request, timeout.Token);
            if (!response.IsSuccessStatusCode
                || !HasOAuthJsonContentType(response)
                || response.Content.Headers.ContentLength > MaximumJsonBytes)
            {
                LogFailure(correlationId);
                return null;
            }

            var body = await ReadBoundedBodyAsync(response, MaximumJsonBytes, timeout.Token);
            if (body is null)
            {
                LogFailure(correlationId);
                return null;
            }

            try
            {
                var configuration = OpenIdConnectConfiguration.Create(Encoding.UTF8.GetString(body));
                _authorityBoundary.ValidateConfiguration(configuration);
                if (!_authorityBoundary.TryCreateEndpoint(
                        configuration.TokenEndpoint,
                        out var tokenEndpoint))
                {
                    LogFailure(correlationId);
                    return null;
                }

                Uri? revocationEndpoint = null;
                if (configuration.RevocationEndpoint is not null
                    && !_authorityBoundary.TryCreateEndpoint(
                        configuration.RevocationEndpoint,
                        out revocationEndpoint))
                {
                    return null;
                }

                return new ProviderMetadata(tokenEndpoint!, revocationEndpoint);
            }
            catch (Exception exception) when (
                exception is JsonException or InvalidOperationException or ArgumentException)
            {
                LogFailure(correlationId);
                return null;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(body);
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            LogFailure(correlationId);
            return null;
        }
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient(HttpClientName);
        return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }

    private static CancellationTokenSource CreateBackchannelTimeout(CancellationToken cancellationToken)
    {
        var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(BackchannelTimeout);
        return timeout;
    }

    private static async Task<byte[]?> ReadBoundedBodyAsync(
        HttpResponseMessage response,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var output = new MemoryStream(Math.Min(maximumBytes, 4_096));
        var buffer = new byte[4_096];
        try
        {
            while (true)
            {
                var read = await input.ReadAsync(buffer, cancellationToken);
                if (read == 0)
                {
                    return output.ToArray();
                }

                if (output.Length + read > maximumBytes)
                {
                    return null;
                }

                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
            if (output.TryGetBuffer(out var outputBuffer))
            {
                CryptographicOperations.ZeroMemory(outputBuffer.AsSpan(0, checked((int)output.Length)));
            }
        }
    }

    private static bool TryParseTokenResponse(byte[] body, out RefreshPayload payload)
    {
        payload = default!;
        try
        {
            using var document = JsonDocument.Parse(body, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 16
            });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || HasDuplicateRecognizedField(root)
                || !TryGetRequiredString(root, "access_token", out var accessToken)
                || !TryGetOptionalNonBlankString(root, "refresh_token", out var refreshToken)
                || !TryGetRequiredString(root, "token_type", out var tokenType)
                || !TryGetOptionalNonBlankString(root, "id_token", out _)
                || !TryGetInt32(root, "expires_in", out var expiresIn)
                || expiresIn is <= 0 or > MaximumAccessTokenLifetimeSeconds
                || !string.Equals(tokenType, "Bearer", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            payload = new RefreshPayload(
                accessToken,
                refreshToken,
                tokenType,
                DateTimeOffset.UtcNow.AddSeconds(expiresIn));
            return true;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return false;
        }
    }

    private static bool IsExplicitInvalidGrant(byte[] body)
    {
        try
        {
            using var document = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 8 });
            return document.RootElement.ValueKind == JsonValueKind.Object
                && TryGetRequiredString(document.RootElement, "error", out var error)
                && string.Equals(error, "invalid_grant", StringComparison.Ordinal);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return false;
        }
    }

    private static void ReplaceTokens(AuthenticationProperties properties, RefreshPayload payload)
    {
        var tokens = properties.GetTokens()
            .Where(token => token.Name is not "access_token" and not "refresh_token"
                and not "id_token" and not "token_type" and not "expires_at")
            .ToList();
        tokens.Add(new AuthenticationToken { Name = "access_token", Value = payload.AccessToken });
        tokens.Add(new AuthenticationToken { Name = "token_type", Value = payload.TokenType });
        tokens.Add(new AuthenticationToken
        {
            Name = "expires_at",
            Value = payload.ExpiresAt.ToString("O", CultureInfo.InvariantCulture)
        });
        AddOptionalToken(
            tokens,
            "refresh_token",
            payload.RefreshToken ?? properties.GetTokenValue("refresh_token"));
        AddOptionalToken(tokens, "id_token", properties.GetTokenValue("id_token"));
        properties.StoreTokens(tokens);
    }

    private static void AddOptionalToken(ICollection<AuthenticationToken> tokens, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            tokens.Add(new AuthenticationToken { Name = name, Value = value });
        }
    }

    internal static bool TryGetUsableAccessToken(
        AuthenticationProperties properties,
        out string token) =>
        TryGetUsableAccessToken(properties, RefreshSkew, out token);

    private static bool TryGetUsableAccessToken(
        AuthenticationProperties properties,
        TimeSpan skew,
        out string token)
    {
        token = properties.GetTokenValue("access_token") ?? string.Empty;
        return !string.IsNullOrWhiteSpace(token)
            && DateTimeOffset.TryParse(
                properties.GetTokenValue("expires_at"),
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var expiresAt)
            && expiresAt > DateTimeOffset.UtcNow + skew;
    }

    private static bool TryGetRequiredString(JsonElement root, string name, out string value)
    {
        value = string.Empty;
        if (!root.TryGetProperty(name, out var property)
            || property.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(property.GetString()))
        {
            return false;
        }

        value = property.GetString()!;
        return true;
    }

    private static bool TryGetOptionalNonBlankString(
        JsonElement root,
        string name,
        out string? value)
    {
        value = null;
        if (!root.TryGetProperty(name, out var property))
        {
            return true;
        }

        if (property.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        value = property.GetString();
        return !string.IsNullOrWhiteSpace(value);
    }

    private static bool HasDuplicateRecognizedField(JsonElement root)
    {
        var recognized = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in root.EnumerateObject())
        {
            if (IsRecognizedTokenField(property.Name) && !recognized.Add(property.Name))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsRecognizedTokenField(string name) =>
        name is "access_token" or "refresh_token" or "id_token" or "token_type" or "expires_in";

    private static bool HasOAuthJsonContentType(HttpResponseMessage response) =>
        string.Equals(
            response.Content.Headers.ContentType?.MediaType,
            "application/json",
            StringComparison.OrdinalIgnoreCase);

    private static bool TryGetInt32(JsonElement root, string name, out int value)
    {
        value = 0;
        return root.TryGetProperty(name, out var property)
            && property.ValueKind == JsonValueKind.Number
            && property.TryGetInt32(out value);
    }

    private void LogFailure(string correlationId) =>
        _logger.LogWarning(
            "OIDC session operation failed. CorrelationId {CorrelationId}",
            correlationId);

    private sealed record ProviderMetadata(Uri TokenEndpoint, Uri? RevocationEndpoint);

    private sealed record RefreshPayload(
        string AccessToken,
        string? RefreshToken,
        string TokenType,
        DateTimeOffset ExpiresAt);

    private sealed record RefreshResult(RefreshDisposition Disposition, RefreshPayload? Payload = null)
    {
        internal static RefreshResult InvalidSession { get; } = new(RefreshDisposition.InvalidSession);
        internal static RefreshResult TransientFailure { get; } = new(RefreshDisposition.TransientFailure);
    }

    private enum RefreshDisposition
    {
        Success,
        InvalidSession,
        TransientFailure
    }
}
