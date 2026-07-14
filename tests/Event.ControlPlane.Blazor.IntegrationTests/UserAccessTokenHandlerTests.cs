// ABOUTME: Verifies that typed API calls use only an unexpired token from the authenticated server ticket.
// ABOUTME: Protects downstream requests from caller-supplied authorization and browser token projection.

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using Event.ControlPlane.Blazor.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Event.ControlPlane.Blazor.IntegrationTests;

public sealed class UserAccessTokenHandlerTests
{
    [Test]
    public async Task SendAsync_OverwritesCallerAuthorizationWithUnexpiredTicketToken()
    {
        const string serverToken = "server-ticket-token";
        var properties = TokenProperties(serverToken, DateTimeOffset.UtcNow.AddMinutes(5));
        var result = AuthenticateResult.Success(new AuthenticationTicket(
            AuthenticatedPrincipal(), properties, CookieAuthenticationDefaults.AuthenticationScheme));
        var capture = new CaptureHandler();
        using var invoker = CreateInvoker(result, capture);
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.test/resource?value=visible")
        {
            Content = new StringContent("safe-body")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "caller-controlled-token");

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(capture.Authorization).IsEqualTo($"Bearer {serverToken}");
        await Assert.That(capture.Uri).DoesNotContain(serverToken);
        await Assert.That(capture.Body).DoesNotContain(serverToken);
    }

    [Test]
    public async Task SendAsync_ExpiredTicketTokenRemovesCallerAuthorization()
    {
        var properties = TokenProperties("expired-server-token", DateTimeOffset.UtcNow.AddMinutes(-1));
        var result = AuthenticateResult.Success(new AuthenticationTicket(
            AuthenticatedPrincipal(), properties, CookieAuthenticationDefaults.AuthenticationScheme));
        var capture = new CaptureHandler();
        using var invoker = CreateInvoker(result, capture);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.test/resource");
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", "caller-value");

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(capture.Authorization).IsNull();
    }

    [Test]
    public async Task SendAsync_MissingAuthenticatedTicketForwardsNoAuthorization()
    {
        var capture = new CaptureHandler();
        using var invoker = CreateInvoker(AuthenticateResult.NoResult(), capture);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.test/resource");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "caller-value");

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        await Assert.That(capture.Authorization).IsNull();
    }

    private static HttpMessageInvoker CreateInvoker(AuthenticateResult result, HttpMessageHandler innerHandler)
    {
        var services = new ServiceCollection()
            .AddSingleton<IAuthenticationService>(new StubAuthenticationService(result))
            .BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        var accessor = new HttpContextAccessor { HttpContext = context };
        return new HttpMessageInvoker(new UserAccessTokenHandler(accessor) { InnerHandler = innerHandler });
    }

    private static AuthenticationProperties TokenProperties(string token, DateTimeOffset expiresAt)
    {
        var properties = new AuthenticationProperties();
        properties.StoreTokens(
        [
            new AuthenticationToken { Name = "access_token", Value = token },
            new AuthenticationToken
            {
                Name = "expires_at",
                Value = expiresAt.ToString("O", CultureInfo.InvariantCulture)
            }
        ]);
        return properties;
    }

    private static ClaimsPrincipal AuthenticatedPrincipal() =>
        new(new ClaimsIdentity([new Claim("sub", "operator")], "test"));

    private sealed class CaptureHandler : HttpMessageHandler
    {
        public string? Authorization { get; private set; }
        public string Uri { get; private set; } = string.Empty;
        public string Body { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Authorization = request.Headers.Authorization?.ToString();
            Uri = request.RequestUri?.ToString() ?? string.Empty;
            Body = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private sealed class StubAuthenticationService(AuthenticateResult result) : IAuthenticationService
    {
        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) =>
            Task.FromResult(result);

        public Task ChallengeAsync(
            HttpContext context,
            string? scheme,
            AuthenticationProperties? properties) => Task.CompletedTask;

        public Task ForbidAsync(
            HttpContext context,
            string? scheme,
            AuthenticationProperties? properties) => Task.CompletedTask;

        public Task SignInAsync(
            HttpContext context,
            string? scheme,
            ClaimsPrincipal principal,
            AuthenticationProperties? properties) => Task.CompletedTask;

        public Task SignOutAsync(
            HttpContext context,
            string? scheme,
            AuthenticationProperties? properties) => Task.CompletedTask;
    }
}
