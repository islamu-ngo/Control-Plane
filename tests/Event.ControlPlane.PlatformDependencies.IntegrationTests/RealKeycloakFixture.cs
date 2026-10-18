// ABOUTME: Owns one isolated AppHost-managed Keycloak and PostgreSQL test environment.
// ABOUTME: Drives confidential authorization-code/PKCE and administrative scope changes over real HTTP.

using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Microsoft.AspNetCore.WebUtilities;

namespace Event.ControlPlane.PlatformDependencies.IntegrationTests;

internal sealed partial class RealKeycloakFixture : IAsyncDisposable
{
    private const string MainRealm = "ISLAMU-Control-Plane-Admin";
    private const string AdminPassword = "local-development-only";
    private const string SvixJwtSecret = "local-development-svix-jwt-secret-20260715";
    private static readonly TimeSpan DefaultStopTransitionTimeout = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan ResourceCommandTimeout = TimeSpan.FromSeconds(30);
    private readonly DistributedApplication _application;
    private readonly LoopbackApiRelay? _apiRelay;
    private readonly HttpClient _providerClient;
    private static IReadOnlyList<string> ContainerStopStates { get; } =
        [KnownResourceStates.Exited, KnownResourceStates.Finished, "Terminated"];

    private RealKeycloakFixture(
        DistributedApplication application,
        Uri providerBaseUri,
        Uri cerbosEndpoint,
        Uri svixBaseUri,
        Uri svixReceiverBaseUri,
        string databaseConnectionString,
        Uri? apiBaseUri,
        Uri? blazorBaseUri,
        LoopbackApiRelay? apiRelay)
    {
        _application = application;
        ProviderBaseUri = providerBaseUri;
        CerbosEndpoint = cerbosEndpoint;
        SvixBaseUri = svixBaseUri;
        SvixReceiverBaseUri = svixReceiverBaseUri;
        DatabaseConnectionString = databaseConnectionString;
        ApiBaseUri = apiBaseUri;
        BlazorBaseUri = blazorBaseUri;
        _apiRelay = apiRelay;
        _providerClient = new HttpClient { BaseAddress = providerBaseUri };
    }

    internal Uri ProviderBaseUri { get; }
    internal Uri CerbosEndpoint { get; }
    internal Uri SvixBaseUri { get; }
    internal Uri SvixReceiverBaseUri { get; }
    internal Uri SvixReceiverWebhookUri { get; } = new("http://svix-receiver:8080/webhooks");
    internal string SvixAuthToken => CreateSvixToken();
    internal string DatabaseConnectionString { get; }
    internal Uri? ApiBaseUri { get; }
    internal Uri BffApiBaseUri => RequiredApiRelay().ListenUri;
    internal Uri? BlazorBaseUri { get; }
    internal string Authority => new Uri(ProviderBaseUri, $"realms/{MainRealm}").AbsoluteUri.TrimEnd('/');

    internal static Task<RealKeycloakFixture> StartAsync() =>
        StartAsync(fullSecurityGraph: false, stateRoot: null);

    internal static Task<RealKeycloakFixture> StartSecurityContractAsync(string stateRoot) =>
        StartAsync(fullSecurityGraph: true, stateRoot);

    private static async Task<RealKeycloakFixture> StartAsync(
        bool fullSecurityGraph,
        string? stateRoot)
    {
        LoopbackApiRelay? apiRelay = fullSecurityGraph ? LoopbackApiRelay.Start() : null;
        bool relayTransferred = false;
        try
        {
        string[] arguments = fullSecurityGraph
            ?
            [
                "SecurityContractFullGraph=true",
                $"SecurityContractStateRoot={stateRoot}",
                $"SecurityContractApiProxyUrl={apiRelay!.ListenUri.AbsoluteUri}"
            ]
            : ["PlatformDependenciesOnly=true"];
        var builder = await DistributedApplicationTestingBuilder
            .CreateAsync<Projects.Event_ControlPlane_AppHost>(arguments);
        var resources = builder.Resources.Select(resource => resource.Name).ToArray();
        if (!resources.Contains("keycloak", StringComparer.Ordinal)
            || !resources.Contains("postgres", StringComparer.Ordinal)
            || !resources.Contains("svix", StringComparer.Ordinal)
            || !resources.Contains("svix-receiver", StringComparer.Ordinal)
            || fullSecurityGraph != resources.Contains(
                "control-plane-migrationservice",
                StringComparer.Ordinal)
            || fullSecurityGraph != resources.Contains("control-plane-api", StringComparer.Ordinal)
            || fullSecurityGraph != resources.Contains("control-plane-blazor", StringComparer.Ordinal))
        {
            throw new InvalidOperationException("The requested security test graph is not isolated.");
        }

        var application = await builder.BuildAsync();
        try
        {
            await application.StartAsync();
            await WaitForHealthyAsync(application, "keycloak");
            await WaitForHealthyAsync(application, "cerbos-authorization");
            await WaitForHealthyAsync(application, "svix");
            await WaitForHealthyAsync(application, "svix-receiver");
            if (fullSecurityGraph)
            {
                await WaitForHealthyAsync(
                    application,
                    "control-plane-api",
                    TimeSpan.FromMinutes(4));
            }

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
            var svixReceiverClient = application.CreateHttpClient("svix-receiver", "http");
            var svixReceiverBaseUri = svixReceiverClient.BaseAddress
                ?? throw new InvalidOperationException("The Svix receiver did not expose an HTTP endpoint.");
            svixReceiverClient.Dispose();
            var connection = await application.GetConnectionStringAsync("ControlPlaneDb")
                ?? throw new InvalidOperationException("PostgreSQL did not expose a connection string.");
            Uri? apiBaseUri = null;
            Uri? blazorBaseUri = null;
            if (fullSecurityGraph)
            {
                using var apiClient = application.CreateHttpClient("control-plane-api", "http");
                apiBaseUri = apiClient.BaseAddress
                    ?? throw new InvalidOperationException("The API did not expose an HTTP endpoint.");
                apiRelay!.SetUpstream(apiBaseUri);
                apiRelay.Resume();
                await WaitForHealthyAsync(
                    application,
                    "control-plane-blazor",
                    TimeSpan.FromMinutes(2));
                using var blazorClient = application.CreateHttpClient("control-plane-blazor", "http");
                blazorBaseUri = blazorClient.BaseAddress
                    ?? throw new InvalidOperationException("Blazor did not expose an HTTP endpoint.");
            }

            var fixture = new RealKeycloakFixture(
                application,
                providerBaseUri,
                cerbosEndpoint,
                svixBaseUri,
                svixReceiverBaseUri,
                connection,
                apiBaseUri,
                blazorBaseUri,
                apiRelay);
            relayTransferred = true;
            return fixture;
        }
        catch
        {
            await application.DisposeAsync();
            throw;
        }
        }
        finally
        {
            if (!relayTransferred && apiRelay is not null)
            {
                await apiRelay.DisposeAsync();
            }
        }
    }

    private static async Task WaitForHealthyAsync(
        DistributedApplication application,
        string resourceName,
        TimeSpan? timeout = null)
    {
        try
        {
            await application.ResourceNotifications.WaitForResourceHealthyAsync(resourceName)
                .WaitAsync(timeout ?? TimeSpan.FromMinutes(2));
        }
        catch (TimeoutException exception)
        {
            throw new TimeoutException($"Resource health timed out: {resourceName}.", exception);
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

    internal Task<ResourceTransitionEvidence> StopKeycloakAsync() =>
        StopResourceAsync("keycloak", ContainerStopStates);

    internal Task<ResourceTransitionEvidence> StartKeycloakAsync() =>
        StartResourceAsync("keycloak");

    internal Task<ResourceTransitionEvidence> StopCerbosAsync() =>
        StopResourceAsync("cerbos-authorization", ContainerStopStates);

    internal Task<ResourceTransitionEvidence> StartCerbosAsync() =>
        StartResourceAsync("cerbos-authorization");

    internal Task<ResourceTransitionEvidence> StopSvixAsync() =>
        StopResourceAsync("svix", ContainerStopStates);

    internal Task<ResourceTransitionEvidence> StartSvixAsync() =>
        StartResourceAsync("svix");

    internal void BlockApi()
    {
        RequiredApiRelay().Block();
        Console.WriteLine("SAFE_TASK11 Stage=BlockSent");
    }

    internal void ResumeApi()
    {
        RequiredApiRelay().Resume();
        Console.WriteLine("SAFE_TASK11 Stage=ResumeSent");
    }

    private LoopbackApiRelay RequiredApiRelay() =>
        _apiRelay ?? throw new InvalidOperationException(
            "The API relay is available only for the full security contract graph.");

    private async Task<ResourceTransitionEvidence> StopResourceAsync(
        string resourceName,
        IReadOnlyList<string> terminalStates)
    {
        ResourceCommandTarget target = RequireCommand(
            resourceName,
            KnownResourceCommands.StopCommand);
        Stopwatch commandElapsed = Stopwatch.StartNew();
        ExecuteCommandResult result = await ExecuteCommandAsync(
            resourceName,
            target,
            KnownResourceCommands.StopCommand);
        commandElapsed.Stop();
        if (!result.Success)
        {
            throw CommandFailure(resourceName, target, result);
        }

        if (TryGetCurrentState(resourceName, out ResourceEvent? current)
            && IsExpectedTerminalState(
                target.ResourceEvent.ResourceId,
                current!.ResourceId,
                current.Snapshot.State?.Text,
                terminalStates))
        {
            return ResourceTransitionEvidence.From(
                current,
                result,
                FingerprintCommandMessage(result.Message),
                commandElapsed.ElapsedMilliseconds);
        }

        try
        {
            ResourceEvent stopped = await _application.ResourceNotifications.WaitForResourceAsync(
                    resourceName,
                    resourceEvent => IsExpectedTerminalState(
                        target.ResourceEvent.ResourceId,
                        resourceEvent.ResourceId,
                        resourceEvent.Snapshot.State?.Text,
                        terminalStates))
                .WaitAsync(DefaultStopTransitionTimeout);
            return ResourceTransitionEvidence.From(
                stopped,
                result,
                FingerprintCommandMessage(result.Message),
                commandElapsed.ElapsedMilliseconds);
        }
        catch (Exception exception) when (exception is TimeoutException or OperationCanceledException)
        {
            throw TransitionFailure(
                resourceName,
                target.ResourceEvent.ResourceId,
                KnownResourceCommands.StopCommand,
                result,
                commandElapsed.ElapsedMilliseconds,
                exception);
        }
    }

    private async Task<ResourceTransitionEvidence> StartResourceAsync(
        string resourceName,
        TimeSpan? timeout = null)
    {
        ResourceCommandTarget target = RequireCommand(
            resourceName,
            KnownResourceCommands.StartCommand);
        Stopwatch commandElapsed = Stopwatch.StartNew();
        ExecuteCommandResult result = await ExecuteCommandAsync(
            resourceName,
            target,
            KnownResourceCommands.StartCommand);
        commandElapsed.Stop();
        if (!result.Success)
        {
            throw CommandFailure(resourceName, target, result);
        }

        try
        {
            await WaitForHealthyAsync(
                _application,
                resourceName,
                timeout ?? TimeSpan.FromMinutes(2));
            return CurrentTransition(resourceName) with
            {
                CommandSuccess = result.Success,
                CommandCanceled = result.Canceled,
                CommandMessage = FingerprintCommandMessage(result.Message),
                CommandElapsedMilliseconds = commandElapsed.ElapsedMilliseconds
            };
        }
        catch (Exception exception) when (exception is TimeoutException or OperationCanceledException)
        {
            throw TransitionFailure(
                resourceName,
                target.ResourceEvent.ResourceId,
                KnownResourceCommands.StartCommand,
                result,
                commandElapsed.ElapsedMilliseconds,
                exception);
        }
    }

    private async Task<ExecuteCommandResult> ExecuteCommandAsync(
        string resourceName,
        ResourceCommandTarget target,
        string commandName)
    {
        using var deadline = new CancellationTokenSource(ResourceCommandTimeout);
        try
        {
            return await _application.ResourceCommands.ExecuteCommandAsync(
                target.ResourceEvent.ResourceId,
                commandName,
                deadline.Token);
        }
        catch (OperationCanceledException exception) when (deadline.IsCancellationRequested)
        {
            throw new TimeoutException(
                $"Resource command timed out. Resource={resourceName}; Command={commandName}; "
                + $"TimeoutMilliseconds={ResourceCommandTimeout.TotalMilliseconds}.",
                exception);
        }
    }

    private ResourceCommandTarget RequireCommand(string resourceName, string commandName)
    {
        if (!_application.ResourceNotifications.TryGetCurrentState(
                resourceName,
                out ResourceEvent? resourceEvent)
            || resourceEvent is null)
        {
            throw new InvalidOperationException(
                $"Resource command unavailable. Resource={resourceName}; Command={commandName}; "
                + "State=unknown; Availability=not-found.");
        }

        ResourceCommandSnapshot? command = resourceEvent.Snapshot.Commands
            .SingleOrDefault(candidate => string.Equals(
                candidate.Name,
                commandName,
                StringComparison.Ordinal));
        if (command is null)
        {
            throw new InvalidOperationException(
                $"Resource command unavailable. Resource={resourceName}; Command={commandName}; "
                + $"State={resourceEvent.Snapshot.State?.Text ?? "unknown"}; "
                + "UiState=not-found.");
        }

        return new(resourceEvent, command);
    }

    private InvalidOperationException CommandFailure(
        string resourceName,
        ResourceCommandTarget target,
        ExecuteCommandResult result)
    {
        ResourceTransitionEvidence current = CurrentTransition(resourceName);
        ResourceCommandMessageEvidence message = FingerprintCommandMessage(result.Message);
#pragma warning disable CS0618
        ResourceCommandMessageEvidence error = FingerprintCommandMessage(result.ErrorMessage);
#pragma warning restore CS0618
        return new InvalidOperationException(
            $"Resource command failed. Resource={resourceName}; Command={target.Command.Name}; "
            + $"UiState={target.Command.State}; State={current.State}; ExitCode={current.ExitCode}; "
            + $"Success={result.Success}; Canceled={result.Canceled}; "
            + $"Message={message}; Error={error}.");
    }

    private InvalidOperationException TransitionFailure(
        string resourceName,
        string resourceId,
        string commandName,
        ExecuteCommandResult result,
        long commandElapsedMilliseconds,
        Exception exception)
    {
        ResourceTransitionEvidence current = CurrentTransition(resourceName);
        ResourceCommandMessageEvidence message = FingerprintCommandMessage(result.Message);
        return new InvalidOperationException(
            $"Resource transition timed out. Resource={resourceName}; Command={commandName}; "
            + $"ExpectedResourceId={resourceId}; ResourceId={current.ResourceId}; "
            + $"State={current.State}; ExitCode={current.ExitCode}; ProcessIdPresent={current.ProcessIdPresent}; "
            + $"CommandSuccess={result.Success}; CommandCanceled={result.Canceled}; "
            + $"CommandMessage={message}; CommandElapsedMilliseconds={commandElapsedMilliseconds}; "
            + $"FailureType={exception.GetType().Name}.");
    }

    private ResourceTransitionEvidence CurrentTransition(string resourceName)
    {
        return _application.ResourceNotifications.TryGetCurrentState(
                resourceName,
                out ResourceEvent? resourceEvent)
            && resourceEvent is not null
                ? ResourceTransitionEvidence.From(resourceEvent)
                : new("unknown", null);
    }

    private bool TryGetCurrentState(string resourceName, out ResourceEvent? resourceEvent) =>
        _application.ResourceNotifications.TryGetCurrentState(resourceName, out resourceEvent)
        && resourceEvent is not null;

    internal static bool IsExpectedTerminalState(
        string expectedResourceId,
        string actualResourceId,
        string? actualState,
        IReadOnlyList<string> terminalStates) =>
        string.Equals(actualResourceId, expectedResourceId, StringComparison.Ordinal)
        && terminalStates.Contains(
            actualState ?? string.Empty,
            StringComparer.Ordinal);

    internal static ResourceCommandMessageEvidence FingerprintCommandMessage(string? message)
    {
        string value = message ?? string.Empty;
        string normalized = value.ToLowerInvariant();
        string classification = string.IsNullOrEmpty(value)
            ? "none"
            : normalized.Contains("timeout", StringComparison.Ordinal)
                || normalized.Contains("timed out", StringComparison.Ordinal)
                    ? "timeout"
                    : normalized.Contains("unavailable", StringComparison.Ordinal)
                        || normalized.Contains("not available", StringComparison.Ordinal)
                        || normalized.Contains("disabled", StringComparison.Ordinal)
                            ? "unavailable"
                            : normalized.Contains("not found", StringComparison.Ordinal)
                                || normalized.Contains("could not find", StringComparison.Ordinal)
                                || normalized.Contains("does not exist", StringComparison.Ordinal)
                                    ? "not-found"
                                    : normalized.Contains("dcp", StringComparison.Ordinal)
                                        || normalized.Contains("failed", StringComparison.Ordinal)
                                        || normalized.Contains("failure", StringComparison.Ordinal)
                                            ? "dcp-failure"
                                            : "unclassified";
        string sha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
        return new(classification, value.Length, sha256);
    }

    public async ValueTask DisposeAsync()
    {
        _providerClient.Dispose();
        try
        {
            await _application.DisposeAsync();
        }
        finally
        {
            if (_apiRelay is not null)
            {
                await _apiRelay.DisposeAsync();
            }
        }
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

internal readonly record struct ResourceTransitionEvidence(
    string State,
    int? ExitCode,
    bool? CommandSuccess = null,
    bool? CommandCanceled = null,
    ResourceCommandMessageEvidence? CommandMessage = null,
    long? CommandElapsedMilliseconds = null,
    string ResourceId = "unknown",
    bool ProcessIdPresent = false)
{
    internal static ResourceTransitionEvidence From(ResourceEvent resourceEvent) =>
        new(
            resourceEvent.Snapshot.State?.Text ?? "unknown",
            resourceEvent.Snapshot.ExitCode,
            ResourceId: resourceEvent.ResourceId,
            ProcessIdPresent: resourceEvent.Snapshot.Properties.Any(IsProcessIdPresent));

    internal static ResourceTransitionEvidence From(
        ResourceEvent resourceEvent,
        ExecuteCommandResult result,
        ResourceCommandMessageEvidence commandMessage,
        long commandElapsedMilliseconds) =>
        new(
            resourceEvent.Snapshot.State?.Text ?? "unknown",
            resourceEvent.Snapshot.ExitCode,
            result.Success,
            result.Canceled,
            commandMessage,
            commandElapsedMilliseconds,
            resourceEvent.ResourceId,
            resourceEvent.Snapshot.Properties.Any(IsProcessIdPresent));

    private static bool IsProcessIdPresent(ResourcePropertySnapshot property) =>
        property.Name.EndsWith(".pid", StringComparison.OrdinalIgnoreCase)
        && property.Value switch
        {
            int value => value > 0,
            long value => value > 0,
            string value => long.TryParse(value, out long parsed) && parsed > 0,
            _ => false
        };
}

internal readonly record struct ResourceCommandTarget(
    ResourceEvent ResourceEvent,
    ResourceCommandSnapshot Command);

internal readonly record struct ResourceCommandMessageEvidence(
    string Classification,
    int Length,
    string Sha256);
