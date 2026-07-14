// ABOUTME: Replaces administrator claims with authority verified by the server-side API.
// ABOUTME: Removes forged or stale local claims before every lookup and fails closed without secret logs.

using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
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
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<bool> EnrichAsync(
        ClaimsPrincipal principal,
        AuthenticationProperties properties,
        CancellationToken cancellationToken)
    {
        RemoveAdminClaims(principal);
        var bearerValue = properties.GetTokenValue("access_token");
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

            var authority = await response.Content.ReadFromJsonAsync<AdminAuthorityResponse>(
                JsonOptions,
                cancellationToken);
            if (authority is null)
            {
                logger.LogWarning("Control Plane administrator authority verification failed.");
                return false;
            }

            return ReplaceAdminClaims(principal, authority);
        }
        catch (Exception)
        {
            logger.LogWarning("Control Plane administrator authority verification failed.");
            return false;
        }
    }

    private static void RemoveAdminClaims(ClaimsPrincipal principal)
    {
        foreach (var identity in principal.Identities)
        {
            foreach (var claim in identity.Claims
                         .Where(claim => claim.Type.StartsWith(AdminClaimPrefix, StringComparison.Ordinal))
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
        if (identity is null)
        {
            return false;
        }

        if (authority.IsInstanceAdmin)
        {
            identity.AddClaim(new Claim(ControlPlaneAuthenticationDefaults.InstanceAdminClaim, "true"));
        }

        identity.AddClaims(authority.AdminTenantIds.Select(id => new Claim(TenantAdminClaim, id.ToString())));
        identity.AddClaims(authority.AdminOrganizationIds.Select(id => new Claim(OrganizationAdminClaim, id.ToString())));
        return true;
    }

    private sealed class AdminAuthorityResponse
    {
        public bool IsInstanceAdmin { get; init; }
        public IReadOnlyList<Guid> AdminTenantIds { get; init; } = [];
        public IReadOnlyList<Guid> AdminOrganizationIds { get; init; } = [];
    }
}
