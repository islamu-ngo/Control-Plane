// ABOUTME: Maps minimal private login, logout, and forbidden endpoints for the Interactive Server host.
// ABOUTME: Enforces strict local returns, generic unconfigured failure, authorization, and antiforgery.

using Event.ControlPlane.Blazor.Authentication;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;

namespace Event.ControlPlane.Blazor.Endpoints;

public static class ControlPlaneAuthEndpointExtensions
{
    public static WebApplication MapControlPlaneAuthEndpoints(this WebApplication app)
    {
        app.MapGet("/auth/login", LoginAsync).AllowAnonymous();
        var signout = app.MapPost("/auth/signout", SignOutAsync)
            .RequireAuthorization()
            .WithMetadata(new RequireAntiforgeryTokenAttribute());
        signout.AddEndpointFilter(async (context, next) =>
        {
            var validation = context.HttpContext.Features.Get<IAntiforgeryValidationFeature>();
            if (validation is { IsValid: false })
            {
                return Results.Problem(
                    title: "Antiforgery validation failed",
                    statusCode: StatusCodes.Status400BadRequest);
            }

            return await next(context);
        });
        app.MapGet("/forbidden", () => Results.Problem(
                title: "Access denied",
                statusCode: StatusCodes.Status403Forbidden))
            .AllowAnonymous();
        return app;
    }

    private static async Task LoginAsync(HttpContext context, BlazorOidcOptions oidc)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (!oidc.IsConfigured)
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsJsonAsync(new
            {
                title = "Authentication is not configured.",
                status = StatusCodes.Status503ServiceUnavailable
            });
            return;
        }

        await context.ChallengeAsync(
            OpenIdConnectDefaults.AuthenticationScheme,
            new AuthenticationProperties
            {
                RedirectUri = ReturnUrlNormalizer.Normalize(context.Request.Query["returnUrl"])
            });
    }

    private static async Task SignOutAsync(
        HttpContext context,
        BlazorOidcOptions oidc,
        OidcSessionTokenService sessionTokens,
        ProtectedTicketStore ticketStore,
        ILoggerFactory loggerFactory)
    {
        context.Response.Headers.CacheControl = "no-store";
        var correlationId = context.TraceIdentifier;
        var redirectUri = ReturnUrlNormalizer.Normalize(context.Request.Query["returnUrl"]);
        var properties = new AuthenticationProperties { RedirectUri = redirectUri };
        var sessionKey = await GetOpaqueSessionKeyAsync(context, loggerFactory, correlationId);

        string? idTokenHint = null;
        if (sessionKey is not null)
        {
            ProtectedTicketStore.SessionLease? sessionLease = null;
            try
            {
                sessionLease = await ticketStore.TryAcquireLeaseAsync(
                    sessionKey,
                    TimeSpan.FromSeconds(15),
                    CancellationToken.None);
                if (sessionLease is not null)
                {
                    idTokenHint = await PrepareCurrentLogoutAsync(
                        sessionKey,
                        sessionLease,
                        oidc,
                        sessionTokens,
                        ticketStore,
                        loggerFactory,
                        correlationId);
                }
                else
                {
                    await ticketStore.RemoveSessionAsync(sessionKey, CancellationToken.None);
                }
            }
            catch
            {
                LogFailure(loggerFactory, correlationId);
            }
            finally
            {
                if (sessionLease is not null)
                {
                    try
                    {
                        await sessionLease.DisposeAsync();
                    }
                    catch
                    {
                        LogFailure(loggerFactory, correlationId);
                    }
                }
            }
        }

        if (idTokenHint is not null)
        {
            properties.StoreTokens(
            [
                new AuthenticationToken { Name = "id_token", Value = idTokenHint }
            ]);
        }

        try
        {
            await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme, properties);
        }
        catch
        {
            LogFailure(loggerFactory, correlationId);
        }

        var providerLogoutStarted = false;
        if (oidc.IsConfigured)
        {
            var originalRequestAborted = context.RequestAborted;
            using var providerTimeout = CancellationTokenSource.CreateLinkedTokenSource(originalRequestAborted);
            providerTimeout.CancelAfter(TimeSpan.FromSeconds(5));
            context.RequestAborted = providerTimeout.Token;
            try
            {
                await context.SignOutAsync(OpenIdConnectDefaults.AuthenticationScheme, properties);
                providerLogoutStarted = true;
            }
            catch
            {
                LogFailure(loggerFactory, correlationId);
            }
            finally
            {
                context.RequestAborted = originalRequestAborted;
            }
        }

        if (!providerLogoutStarted && !context.Response.HasStarted)
        {
            context.Response.Redirect(redirectUri);
        }
    }

    private static async Task<string?> GetOpaqueSessionKeyAsync(
        HttpContext context,
        ILoggerFactory loggerFactory,
        string correlationId)
    {
        try
        {
            var authentication = await context.AuthenticateAsync(
                CookieAuthenticationDefaults.AuthenticationScheme);
            return authentication.Ticket is not null
                && ProtectedTicketStore.TryGetSessionKey(authentication.Ticket, out var sessionKey)
                    ? sessionKey
                    : null;
        }
        catch
        {
            LogFailure(loggerFactory, correlationId);
            return null;
        }
    }

    private static async Task<string?> PrepareCurrentLogoutAsync(
        string sessionKey,
        ProtectedTicketStore.SessionLease sessionLease,
        BlazorOidcOptions oidc,
        OidcSessionTokenService sessionTokens,
        ProtectedTicketStore ticketStore,
        ILoggerFactory loggerFactory,
        string correlationId)
    {
        string? idTokenHint = null;
        try
        {
            var currentTicket = await ticketStore.RetrieveForUpdateAsync(
                sessionKey,
                sessionLease,
                CancellationToken.None);
            if (currentTicket is not null)
            {
                var candidate = currentTicket.Properties.GetTokenValue("id_token");
                if (!string.IsNullOrWhiteSpace(candidate)
                    && candidate.Length <= ControlPlaneAuthenticationDefaults.MaximumIdTokenHintLength)
                {
                    idTokenHint = candidate;
                }

                if (oidc.IsConfigured)
                {
                    await sessionTokens.RevokeRefreshTokenAsync(
                        currentTicket,
                        correlationId,
                        CancellationToken.None);
                }
            }
        }
        catch
        {
            LogFailure(loggerFactory, correlationId);
        }
        finally
        {
            try
            {
                await ticketStore.DeleteSessionAsync(
                    sessionKey,
                    sessionLease,
                    CancellationToken.None);
            }
            catch
            {
                LogFailure(loggerFactory, correlationId);
            }
        }

        return idTokenHint;
    }

    private static void LogFailure(ILoggerFactory loggerFactory, string correlationId) =>
        loggerFactory
            .CreateLogger("Event.ControlPlane.Blazor.Authentication.Logout")
            .LogWarning(
                "OIDC logout operation failed. CorrelationId {CorrelationId}",
                correlationId);
}
