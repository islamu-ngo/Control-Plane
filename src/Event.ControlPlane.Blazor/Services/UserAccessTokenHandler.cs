// ABOUTME: Adds only an unexpired access token from the authenticated server cookie ticket to API calls.
// ABOUTME: Clears caller-controlled authorization and never logs, returns, or projects token material.

using System.Globalization;
using System.Net.Http.Headers;
using Event.ControlPlane.Blazor.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Event.ControlPlane.Blazor.Services;

internal sealed class UserAccessTokenHandler(
    IHttpContextAccessor httpContextAccessor,
    OidcSessionTokenService? sessionTokens = null,
    CircuitSessionAccessor? circuitSessions = null) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        request.Headers.Authorization = null;
        var context = httpContextAccessor.HttpContext;
        if (context is not null)
        {
            var authentication = await context.AuthenticateAsync(
                CookieAuthenticationDefaults.AuthenticationScheme);
            if (authentication.Succeeded
                && authentication.Principal?.Identity?.IsAuthenticated == true
                && authentication.Ticket is { } ticket)
            {
                var token = sessionTokens is null
                    ? GetUnexpiredToken(ticket.Properties)
                    : await sessionTokens.GetAccessTokenAsync(
                        ticket,
                        context.TraceIdentifier,
                        cancellationToken);
                if (!string.IsNullOrWhiteSpace(token))
                {
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                }
            }
        }
        else if (sessionTokens is not null
                 && circuitSessions?.Current is { } circuitSession)
        {
            var token = await sessionTokens.GetAccessTokenAsync(
                circuitSession,
                cancellationToken);
            if (!string.IsNullOrWhiteSpace(token))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }
        }

        return await base.SendAsync(request, cancellationToken);
    }

    private static string? GetUnexpiredToken(AuthenticationProperties properties)
    {
        var token = properties.GetTokenValue("access_token");
        return !string.IsNullOrWhiteSpace(token)
            && DateTimeOffset.TryParse(
                properties.GetTokenValue("expires_at"),
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var expiration)
            && expiration > DateTimeOffset.UtcNow
                ? token
                : null;
    }
}
