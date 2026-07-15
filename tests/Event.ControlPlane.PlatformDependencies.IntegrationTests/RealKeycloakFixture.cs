// ABOUTME: Owns one isolated AppHost-managed Keycloak and PostgreSQL test environment.
// ABOUTME: Drives confidential authorization-code/PKCE and administrative scope changes over real HTTP.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aspire.Hosting;
using Aspire.Hosting.Testing;
using Microsoft.AspNetCore.WebUtilities;

namespace Event.ControlPlane.PlatformDependencies.IntegrationTests;

internal sealed partial class RealKeycloakFixture : IAsyncDisposable
{
    private const string MainRealm = "ISLAMU-Control-Plane-Admin";
    private const string AdminPassword = "local-development-only";
    private const string SvixJwtSecret = "local-development-svix-jwt-secret-20260715";
    private readonly DistributedApplication _application;
    private readonly HttpClient _providerClient;

    private RealKeycloakFixture(
        DistributedApplication application,
        Uri providerBaseUri,
        Uri cerbosEndpoint,
        Uri svixBaseUri,
        string databaseConnectionString)
    {
        _application = application;
        ProviderBaseUri = providerBaseUri;
        CerbosEndpoint = cerbosEndpoint;
        SvixBaseUri = svixBaseUri;
        DatabaseConnectionString = databaseConnectionString;
        _providerClient = new HttpClient { BaseAddress = providerBaseUri };
    }

    internal Uri ProviderBaseUri { get; }
    internal Uri CerbosEndpoint { get; }
    internal Uri SvixBaseUri { get; }
    internal string SvixAuthToken => CreateSvixToken();
    internal string DatabaseConnectionString { get; }
    internal string Authority => new Uri(ProviderBaseUri, $"realms/{MainRealm}").AbsoluteUri.TrimEnd('/');

    internal static async Task<RealKeycloakFixture> StartAsync()
    {
        var builder = await DistributedApplicationTestingBuilder
            .CreateAsync<Projects.Event_ControlPlane_AppHost>(["PlatformDependenciesOnly=true"]);
        var resources = builder.Resources.Select(resource => resource.Name).ToArray();
        if (!resources.Contains("keycloak", StringComparer.Ordinal)
            || !resources.Contains("postgres", StringComparer.Ordinal)
            || !resources.Contains("svix", StringComparer.Ordinal)
            || resources.Contains("control-plane-migrationservice", StringComparer.Ordinal)
            || resources.Contains("control-plane-api", StringComparer.Ordinal)
            || resources.Contains("control-plane-blazor", StringComparer.Ordinal))
        {
            throw new InvalidOperationException("The platform dependency test graph is not isolated.");
        }

        var application = await builder.BuildAsync();
        try
        {
            await application.StartAsync();
            await application.ResourceNotifications.WaitForResourceHealthyAsync("keycloak")
                .WaitAsync(TimeSpan.FromMinutes(2));
            await application.ResourceNotifications.WaitForResourceHealthyAsync("cerbos-authorization")
                .WaitAsync(TimeSpan.FromMinutes(2));
            await application.ResourceNotifications.WaitForResourceHealthyAsync("svix")
                .WaitAsync(TimeSpan.FromMinutes(2));
            var providerClient = application.CreateHttpClient("keycloak", "http");
            var providerBaseUri = providerClient.BaseAddress
                ?? throw new InvalidOperationException("Keycloak did not expose an HTTP endpoint.");
            providerClient.Dispose();
            var cerbosClient = application.CreateHttpClient("cerbos-authorization", "grpc");
            var cerbosEndpoint = cerbosClient.BaseAddress
                ?? throw new InvalidOperationException("Cerbos did not expose a gRPC endpoint.");
            cerbosClient.Dispose();
            var svixClient = application.CreateHttpClient("svix", "http");
            var svixBaseUri = svixClient.BaseAddress
                ?? throw new InvalidOperationException("Svix did not expose an HTTP endpoint.");
            svixClient.Dispose();
            var connection = await application.GetConnectionStringAsync("ControlPlaneDb")
                ?? throw new InvalidOperationException("PostgreSQL did not expose a connection string.");
            return new RealKeycloakFixture(application, providerBaseUri, cerbosEndpoint, svixBaseUri, connection);
        }
        catch
        {
            await application.DisposeAsync();
            throw;
        }
    }

    internal async Task<Uri> SubmitLoginAsync(
        Uri authorizationUri,
        string username,
        string password)
    {
        using var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false
        };
        using var browser = new HttpClient(handler);
        using var loginPage = await browser.GetAsync(authorizationUri);
        loginPage.EnsureSuccessStatusCode();
        var html = await loginPage.Content.ReadAsStringAsync();
        var cookieHeader = loginPage.Headers.TryGetValues("Set-Cookie", out var setCookies)
            ? string.Join("; ", setCookies.Select(value => value.Split(';', 2)[0]))
            : throw new InvalidOperationException("Keycloak did not establish an authorization session.");
        var match = LoginActionRegex().Match(html);
        if (!match.Success)
        {
            throw new InvalidOperationException("Keycloak did not return its login form.");
        }

        var actionValue = WebUtility.HtmlDecode(match.Groups["action"].Value);
        var action = Uri.TryCreate(actionValue, UriKind.Absolute, out var absoluteAction)
            ? absoluteAction
            : new Uri(authorizationUri, actionValue);
        using var request = new HttpRequestMessage(HttpMethod.Post, action)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["username"] = username,
                ["password"] = password,
                ["credentialId"] = string.Empty,
                ["login"] = "Sign In"
            })
        };
        request.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
        using var response = await browser.SendAsync(request);
        if ((int)response.StatusCode is < 300 or >= 400 || response.Headers.Location is null)
        {
            var responseHtml = await response.Content.ReadAsStringAsync();
            var feedback = FeedbackRegex().Match(responseHtml);
            var heading = HeadingRegex().Match(responseHtml);
            var detailSource = feedback.Success ? feedback.Groups["text"].Value : heading.Groups["text"].Value;
            var detail = string.IsNullOrWhiteSpace(detailSource)
                ? "No provider feedback was returned."
                : WebUtility.HtmlDecode(StripTagsRegex().Replace(detailSource, string.Empty)).Trim();
            throw new InvalidOperationException(
                $"Keycloak did not complete the authorization request ({(int)response.StatusCode}): {detail}");
        }

        return response.Headers.Location.IsAbsoluteUri
            ? response.Headers.Location
            : new Uri(authorizationUri, response.Headers.Location);
    }

    internal async Task<TokenSet> AuthorizeCodeAsync(
        string realm,
        string clientSecret,
        string username = "operator",
        string password = AdminPassword,
        string? scope = "openid profile email")
    {
        const string clientId = "islamu-event-control-plane";
        const string redirectUri = "https://localhost/signin-oidc";
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var authorization = QueryHelpers.AddQueryString(
            new Uri(ProviderBaseUri, $"realms/{realm}/protocol/openid-connect/auth").AbsoluteUri,
            new Dictionary<string, string?>
            {
                ["client_id"] = clientId,
                ["redirect_uri"] = redirectUri,
                ["response_type"] = "code",
                ["scope"] = scope,
                ["code_challenge"] = challenge,
                ["code_challenge_method"] = "S256",
                ["state"] = Guid.CreateVersion7().ToString("N")
            });
        var callback = await SubmitLoginAsync(new Uri(authorization), username, password);
        var query = QueryHelpers.ParseQuery(callback.Query);
        if (!query.TryGetValue("code", out var codes) || codes.Count != 1)
        {
            var error = query.TryGetValue("error", out var errors) ? errors.SingleOrDefault() : null;
            var description = query.TryGetValue("error_description", out var descriptions)
                ? descriptions.SingleOrDefault()
                : null;
            throw new InvalidOperationException(
                $"Keycloak did not return one authorization code: {error ?? "unknown"} "
                + $"{description ?? "No provider description."} "
                + $"Callback={callback.IdnHost}{callback.AbsolutePath}; keys=[{string.Join(',', query.Keys)}]");
        }

        var code = codes[0]!;
        using var response = await _providerClient.PostAsync(
            $"realms/{realm}/protocol/openid-connect/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["client_id"] = clientId,
                ["client_secret"] = clientSecret,
                ["redirect_uri"] = redirectUri,
                ["code"] = code,
                ["code_verifier"] = verifier
            }));
        response.EnsureSuccessStatusCode();
        return await TokenSet.ReadAsync(response);
    }

    internal async Task<TokenSet> GetPartnerTokenAsync()
    {
        using var response = await _providerClient.PostAsync(
            $"realms/{MainRealm}/protocol/openid-connect/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = "event-control-plane-partner-automation",
                ["client_secret"] = "partner-local-development-only"
            }));
        response.EnsureSuccessStatusCode();
        return await TokenSet.ReadAsync(response);
    }

    internal async Task<IDisposable> DetachOperatorScopeAsync()
    {
        var adminToken = await GetAdminTokenAsync();
        using var clientsRequest = AuthorizedGet(
            $"admin/realms/{MainRealm}/clients?clientId=islamu-event-control-plane",
            adminToken);
        using var clientsResponse = await _providerClient.SendAsync(clientsRequest);
        clientsResponse.EnsureSuccessStatusCode();
        using var clients = JsonDocument.Parse(await clientsResponse.Content.ReadAsStringAsync());
        var clientUuid = clients.RootElement.EnumerateArray().Single().GetProperty("id").GetString()!;

        using var scopesRequest = AuthorizedGet($"admin/realms/{MainRealm}/client-scopes", adminToken);
        using var scopesResponse = await _providerClient.SendAsync(scopesRequest);
        scopesResponse.EnsureSuccessStatusCode();
        using var scopes = JsonDocument.Parse(await scopesResponse.Content.ReadAsStringAsync());
        var scopeUuid = scopes.RootElement.EnumerateArray()
            .Single(scope => scope.GetProperty("name").GetString() == "control-plane.operator")
            .GetProperty("id")
            .GetString()!;
        var path = $"admin/realms/{MainRealm}/clients/{clientUuid}/default-client-scopes/{scopeUuid}";
        using var remove = new HttpRequestMessage(HttpMethod.Delete, path);
        remove.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        using var removeResponse = await _providerClient.SendAsync(remove);
        removeResponse.EnsureSuccessStatusCode();
        return new AsyncActionDisposable(async () =>
        {
            using var restore = new HttpRequestMessage(HttpMethod.Put, path);
            restore.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            using var restoreResponse = await _providerClient.SendAsync(restore);
            restoreResponse.EnsureSuccessStatusCode();
        });
    }

    internal async Task<IDisposable> CreateOperatorUserAsync(string username, string password)
    {
        var adminToken = await GetAdminTokenAsync();
        using var create = new HttpRequestMessage(HttpMethod.Post, $"admin/realms/{MainRealm}/users")
        {
            Content = JsonContent.Create(new
            {
                username,
                enabled = true,
                emailVerified = true,
                firstName = "Test",
                lastName = "Operator",
                email = $"{username}@localhost.invalid",
                requiredActions = Array.Empty<string>(),
                credentials = new[]
                {
                    new { type = "password", value = password, temporary = false }
                }
            })
        };
        create.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        using var createResponse = await _providerClient.SendAsync(create);
        createResponse.EnsureSuccessStatusCode();
        var userId = createResponse.Headers.Location?.Segments.LastOrDefault()
            ?? throw new InvalidOperationException("Keycloak did not identify the created operator.");

        using var roleRequest = AuthorizedGet(
            $"admin/realms/{MainRealm}/roles/control-plane-operator",
            adminToken);
        using var roleResponse = await _providerClient.SendAsync(roleRequest);
        roleResponse.EnsureSuccessStatusCode();
        using var roleDocument = JsonDocument.Parse(await roleResponse.Content.ReadAsStringAsync());
        using var assign = new HttpRequestMessage(
            HttpMethod.Post,
            $"admin/realms/{MainRealm}/users/{userId}/role-mappings/realm")
        {
            Content = JsonContent.Create(new[]
            {
                new
                {
                    id = roleDocument.RootElement.GetProperty("id").GetString(),
                    name = "control-plane-operator"
                }
            })
        };
        assign.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        using var assignResponse = await _providerClient.SendAsync(assign);
        assignResponse.EnsureSuccessStatusCode();
        return new AsyncActionDisposable(async () =>
        {
            using var delete = new HttpRequestMessage(
                HttpMethod.Delete,
                $"admin/realms/{MainRealm}/users/{userId}");
            delete.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            using var deleteResponse = await _providerClient.SendAsync(delete);
            deleteResponse.EnsureSuccessStatusCode();
        });
    }

    internal async Task StopKeycloakAsync()
    {
        _ = await _application.ResourceCommands.ExecuteCommandAsync("keycloak", "stop");
    }

    internal async Task StopCerbosAsync()
    {
        _ = await _application.ResourceCommands.ExecuteCommandAsync("cerbos-authorization", "stop");
    }

    internal async Task StartCerbosAsync()
    {
        _ = await _application.ResourceCommands.ExecuteCommandAsync("cerbos-authorization", "start");
        await _application.ResourceNotifications.WaitForResourceHealthyAsync("cerbos-authorization")
            .WaitAsync(TimeSpan.FromMinutes(2));
    }

    internal async Task StopSvixAsync()
    {
        _ = await _application.ResourceCommands.ExecuteCommandAsync("svix", "stop");
    }

    internal async Task StartSvixAsync()
    {
        _ = await _application.ResourceCommands.ExecuteCommandAsync("svix", "start");
        await _application.ResourceNotifications.WaitForResourceHealthyAsync("svix")
            .WaitAsync(TimeSpan.FromMinutes(2));
    }

    public async ValueTask DisposeAsync()
    {
        _providerClient.Dispose();
        await _application.DisposeAsync();
    }

    private async Task<string> GetAdminTokenAsync()
    {
        using var response = await _providerClient.PostAsync(
            "realms/master/protocol/openid-connect/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "password",
                ["client_id"] = "admin-cli",
                ["username"] = "admin",
                ["password"] = AdminPassword
            }));
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("access_token").GetString()!;
    }

    private static HttpRequestMessage AuthorizedGet(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private static string Base64Url(byte[] value) =>
        Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string CreateSvixToken()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string header = Base64Url(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}"));
        byte[] payloadBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            iat = now,
            exp = now + 3_600,
            nbf = now - 5,
            iss = "svix-server",
            sub = "org_control_plane_test"
        });
        string payload = Base64Url(payloadBytes);
        byte[] signature = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(SvixJwtSecret),
            Encoding.ASCII.GetBytes($"{header}.{payload}"));
        return $"{header}.{payload}.{Base64Url(signature)}";
    }

    [GeneratedRegex("<form[^>]+id=\"kc-form-login\"[^>]+action=\"(?<action>[^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex LoginActionRegex();

    [GeneratedRegex("id=\"kc-feedback-text\"[^>]*>(?<text>.*?)</", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex FeedbackRegex();

    [GeneratedRegex("<(?:h1|title)[^>]*>(?<text>.*?)</(?:h1|title)>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex HeadingRegex();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex StripTagsRegex();

    internal sealed record TokenSet(string AccessToken, string? IdToken, string? RefreshToken)
    {
        internal static async Task<TokenSet> ReadAsync(HttpResponseMessage response)
        {
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = document.RootElement;
            return new TokenSet(
                root.GetProperty("access_token").GetString()!,
                root.TryGetProperty("id_token", out var idToken) ? idToken.GetString() : null,
                root.TryGetProperty("refresh_token", out var refreshToken) ? refreshToken.GetString() : null);
        }
    }

    private sealed class AsyncActionDisposable(Func<Task> action) : IDisposable
    {
        public void Dispose() => action().GetAwaiter().GetResult();
    }
}
