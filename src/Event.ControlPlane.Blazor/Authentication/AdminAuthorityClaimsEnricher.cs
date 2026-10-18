// ABOUTME: Replaces administrator claims with authority verified by the server-side API.
// ABOUTME: Removes forged or stale local claims before every lookup and fails closed without secret logs.

using System.Net.Http.Headers;
using System.Buffers;
using System.Security.Cryptography;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;

namespace Event.ControlPlane.Blazor.Authentication;

public sealed class AdminAuthorityClaimsEnricher(
    IHttpClientFactory httpClientFactory,
    ILogger<AdminAuthorityClaimsEnricher> logger)
{
    public const string HttpClientName = "ControlPlaneAdminAuthority";
    private const string AdminClaimPrefix = "explore:admin:";
    private const string TenantAdminClaim = $"{AdminClaimPrefix}tenant";
    private const string OrganizationAdminClaim = $"{AdminClaimPrefix}organization";
    private const int MaximumAuthorityResponseBytes = 32 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public async Task<bool> EnrichAsync(
        ClaimsPrincipal principal,
        AuthenticationProperties properties,
        CancellationToken cancellationToken) =>
        await EnrichAsync(
            principal,
            properties.GetTokenValue("access_token"),
            cancellationToken);

    internal async Task<bool> EnrichAsync(
        ClaimsPrincipal principal,
        string? bearerValue,
        CancellationToken cancellationToken)
    {
        RemoveAdminClaims(principal);
        if (string.IsNullOrWhiteSpace(bearerValue))
        {
            return false;
        }

        try
        {
            var client = httpClientFactory.CreateClient(HttpClientName);
            using var request = new HttpRequestMessage(HttpMethod.Get, "api/operator/authority");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerValue);
            using var response = await client.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Control Plane administrator authority verification failed.");
                return false;
            }

            if (!IsJson(response.Content.Headers.ContentType?.MediaType)
                || response.Content.Headers.ContentLength > MaximumAuthorityResponseBytes)
            {
                logger.LogWarning("Control Plane administrator authority verification failed.");
                return false;
            }

            byte[] body = await ReadBoundedBodyAsync(response.Content, cancellationToken);
            try
            {
                return TryDeserializeAuthority(body, out var authority)
                    && ReplaceAdminClaims(principal, authority);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(body);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            logger.LogWarning("Control Plane administrator authority verification failed.");
            return false;
        }
    }

    internal static void RemoveAdminClaims(ClaimsPrincipal principal)
    {
        foreach (var identity in principal.Identities)
        {
            foreach (var claim in identity.Claims
                         .Where(claim => claim.Type.StartsWith(
                             AdminClaimPrefix,
                             StringComparison.OrdinalIgnoreCase))
                         .ToArray())
            {
                identity.RemoveClaim(claim);
            }
        }
    }

    private static bool ReplaceAdminClaims(
        ClaimsPrincipal principal,
        AdminAuthorityResponse authority)
    {
        var identity = principal.Identities.FirstOrDefault(candidate => candidate.IsAuthenticated);
        if (identity is null
            || authority.AdminTenantIds is null
            || authority.AdminOrganizationIds is null)
        {
            return false;
        }

        var claims = new List<Claim>();
        if (authority.IsInstanceAdmin)
        {
            claims.Add(new Claim(ControlPlaneAuthenticationDefaults.InstanceAdminClaim, "true"));
        }

        claims.AddRange(authority.AdminTenantIds.Select(id => new Claim(TenantAdminClaim, id.ToString())));
        claims.AddRange(authority.AdminOrganizationIds.Select(id => new Claim(OrganizationAdminClaim, id.ToString())));
        identity.AddClaims(claims);
        return true;
    }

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

                if (output.Length + read > MaximumAuthorityResponseBytes)
                {
                    throw new InvalidDataException("The authority response exceeded its size limit.");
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

    private static bool TryDeserializeAuthority(
        byte[] body,
        out AdminAuthorityResponse authority)
    {
        authority = null!;
        using JsonDocument document = JsonDocument.Parse(body, new JsonDocumentOptions
        {
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow,
            MaxDepth = 8
        });
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var propertyNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (document.RootElement.EnumerateObject().Any(property => !propertyNames.Add(property.Name)))
        {
            return false;
        }

        authority = JsonSerializer.Deserialize<AdminAuthorityResponse>(body, JsonOptions)!;
        return authority is not null
            && authority.AdminTenantIds is not null
            && authority.AdminOrganizationIds is not null;
    }

    private sealed class AdminAuthorityResponse
    {
        public required bool IsInstanceAdmin { get; init; }
        public required IReadOnlyList<Guid>? AdminTenantIds { get; init; }
        public required IReadOnlyList<Guid>? AdminOrganizationIds { get; init; }
    }
}
