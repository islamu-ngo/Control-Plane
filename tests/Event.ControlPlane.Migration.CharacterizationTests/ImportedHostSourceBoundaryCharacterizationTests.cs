// ABOUTME: Characterizes adapter and private BFF behavior at the migrated host source boundary.
// ABOUTME: Locks safe cancellation, direct server transport, and POST-only logout composition.

namespace Event.ControlPlane.Migration.CharacterizationTests;

public sealed class ImportedHostSourceBoundaryCharacterizationTests
{
    [Test]
    public async Task ApiAdapter_SuccessPathsPreserveTypedResultsAndHalLinks()
    {
        var adapter = ReadImportedSource("src/Event.ControlPlane.Blazor/Services/FleetControlPlaneApiAdapter.cs");
        string[] expectedSuccessContracts =
        [
            "return ControlPlaneResult.Success(map(await send(cancellationToken)));",
            "MapLinks(context._links)",
            "MapLinks(page._links)",
            "MapCustomerSummary",
            "MapFleet",
            "MapConnection",
            "MapDeployment",
            "MapManagedInstance"
        ];

        foreach (var contract in expectedSuccessContracts)
        {
            await Assert.That(adapter).Contains(contract);
        }
    }

    [Test]
    public async Task ApiAdapter_QueryFailuresPreserveEveryImportedStatusMapping()
    {
        var adapter = ReadImportedSource("src/Event.ControlPlane.Blazor/Services/FleetControlPlaneApiAdapter.cs");
        var failureMap = CompactWhitespace(ReadMember(
            adapter,
            "private static (ControlPlaneResultKind Kind, string Code, string Message) DescribeFailure(int statusCode)"));
        (string Statuses, string Kind, string Code)[] expectedMappings =
        [
            ("400 or 422", "ValidationFailed", "control_plane_api_validation_failed"),
            ("401", "Unauthenticated", "control_plane_api_unauthenticated"),
            ("403", "Forbidden", "control_plane_api_forbidden"),
            ("404", "NotFound", "control_plane_api_not_found"),
            ("409", "Conflict", "control_plane_api_conflict"),
            ("429", "RateLimited", "control_plane_api_rate_limited"),
            ("502 or 503 or 504", "Unavailable", "control_plane_api_unavailable")
        ];

        foreach (var (statuses, kind, code) in expectedMappings)
        {
            await Assert.That(failureMap).Contains(
                $"{CompactWhitespace(statuses)}=>(ControlPlaneResultKind.{kind},\"{code}\"");
        }

        await Assert.That(failureMap).Contains(
            "_=>(ControlPlaneResultKind.Failed,\"control_plane_api_failed\"");
        await Assert.That(adapter).Contains("new ControlPlaneProblem(");
        await Assert.That(adapter).Contains("ReadValidationErrors(problem)");
    }

    [Test]
    public async Task ApiAdapter_CommandFailuresPreserveEveryImportedStatusMapping()
    {
        var adapter = ReadImportedSource("src/Event.ControlPlane.Blazor/Services/FleetControlPlaneApiAdapter.cs");
        var send = ReadMember(
            adapter,
            "private async Task<ControlPlaneResult<TModel>> SendAsync<TResponse, TModel>(");

        await Assert.That(send).Contains("catch (Api.ControlPlaneApiException<Api.ProblemDetails> exception)");
        await Assert.That(send).Contains("ApiFailure<TModel>(exception.StatusCode, exception.Result)");
        await Assert.That(send).Contains("catch (Api.ControlPlaneApiException exception)");
        await Assert.That(send).Contains("ApiFailure<TModel>(exception.StatusCode)");
        await Assert.That(adapter.Split("SendAsync(").Length - 1).IsGreaterThan(30);
    }

    [Test]
    public async Task ApiAdapter_MapsNonCallerTimeoutsAndOnlyPropagatesCallerCancellation()
    {
        var adapter = ReadImportedSource("src/Event.ControlPlane.Blazor/Services/FleetControlPlaneApiAdapter.cs");
        var send = ReadMember(
            adapter,
            "private async Task<ControlPlaneResult<TModel>> SendAsync<TResponse, TModel>(");

        await Assert.That(send).Contains("ControlPlaneResultKind.Unavailable");
        await Assert.That(send).Contains("\"control_plane_api_unavailable\"");
        await Assert.That(send).Contains(
            "catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)");
        await Assert.That(send.Split(
            "catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)").Length - 1)
            .IsEqualTo(1);
        await Assert.That(send).Contains("throw;");
        await Assert.That(send).Contains("catch (Exception exception)");
    }

    [Test]
    public async Task LoginRedirect_PreservesAnonymousReturnUrlAndAuthenticatedForbiddenState()
    {
        var redirect = ReadImportedSource("src/Event.ControlPlane.Blazor/Components/RedirectToLogin.razor");

        await Assert.That(redirect).Contains("AuthenticationStateProvider.GetAuthenticationStateAsync()");
        await Assert.That(redirect).Contains("state.User.Identity?.IsAuthenticated == true");
        await Assert.That(redirect).Contains("_forbidden = true;");
        await Assert.That(redirect).Contains("Navigation.ToBaseRelativePath(Navigation.Uri)");
        await Assert.That(redirect).Contains("Uri.EscapeDataString(returnUrl)");
        await Assert.That(redirect).Contains("/auth/login?returnUrl=");
        await Assert.That(redirect).Contains("forceLoad: true");
    }

    [Test]
    public async Task BffComposition_UsesPrivateDirectTransportAndPostOnlyLogoutBoundary()
    {
        var program = ReadImportedSource("src/Event.ControlPlane.Blazor/Program.cs");
        var authentication = ReadImportedSource(
            "src/Event.ControlPlane.Blazor/Authentication/ControlPlaneAuthenticationExtensions.cs");
        var authEndpoints = ReadImportedSource(
            "src/Event.ControlPlane.Blazor/Endpoints/ControlPlaneAuthEndpointExtensions.cs");
        var layout = ReadImportedSource(
            "src/Event.ControlPlane.Blazor/Components/Layout/ControlPlaneLayout.razor");
        var enrichment = ReadImportedSource(
            "src/Event.ControlPlane.Blazor/Authentication/AdminAuthorityClaimsEnricher.cs");

        await Assert.That(program).Contains("AddControlPlaneAuthentication(");
        await Assert.That(program).Contains("AddTransient<UserAccessTokenHandler>()");
        await Assert.That(program).Contains("AddHttpClient(AdminAuthorityClaimsEnricher.HttpClientName");
        await Assert.That(program).Contains("AddHttpClient<BootstrapBffService>");
        await Assert.That(program).Contains("AddHttpClient<IControlPlaneApiClient, ControlPlaneApiClient>");
        await Assert.That(program).Contains(".AddHttpMessageHandler<UserAccessTokenHandler>()");
        await AssertDirectHttpClientBoundaries(
            program,
            [
                "AddHttpClient<ControlPlaneApiHealthCheck>",
                "AddHttpClient(AdminAuthorityClaimsEnricher.HttpClientName",
                "AddHttpClient<BootstrapBffService>",
                "AddHttpClient<IControlPlaneApiClient, ControlPlaneApiClient>"
            ]);
        await AssertDirectHttpClientBoundaries(
            authentication,
            ["AddHttpClient(OidcSessionTokenService.HttpClientName"]);
        await Assert.That(program).Contains("app.UseAuthentication();");
        await Assert.That(program).Contains("app.UseAuthorization();");
        await Assert.That(program).Contains("app.MapControlPlaneAuthEndpoints();");
        await Assert.That(program).DoesNotContain("MapReverseProxy");
        await Assert.That(authEndpoints).Contains("app.MapPost(\"/auth/signout\"");
        await Assert.That(authEndpoints).DoesNotContain("app.MapGet(\"/auth/signout\"");
        await Assert.That(layout).Contains("<form method=\"post\" action=\"/auth/signout\"");
        await Assert.That(layout).Contains("<AntiforgeryToken />");
        await Assert.That(layout).DoesNotContain("href=\"/auth/signout\"");
        await Assert.That(layout).DoesNotContain("access_token");
        await Assert.That(layout).DoesNotContain("Authorization");
        await Assert.That(enrichment).Contains("properties.GetTokenValue(\"access_token\")");
        await Assert.That(System.Text.RegularExpressions.Regex.IsMatch(
            enrichment,
            @"claim\.Type\.StartsWith\(\s*AdminClaimPrefix\s*,\s*StringComparison\.OrdinalIgnoreCase\)"))
            .IsTrue();
        await Assert.That(enrichment).Contains("ReplaceAdminClaims(principal, authority)");
    }

    [Test]
    public async Task BffComposition_RejectsCookieEnabledDirectTransportMutation()
    {
        var program = ReadImportedSource("src/Event.ControlPlane.Blazor/Program.cs");
        var registration = ReadDirectHttpClientRegistrations(program).Single(candidate =>
            candidate.Contains(
                "AddHttpClient<IControlPlaneApiClient, ControlPlaneApiClient>",
                StringComparison.Ordinal));
        var mutated = registration.Replace(
            "UseCookies = false",
            "UseCookies = true",
            StringComparison.Ordinal);

        await Assert.That(IsCookieIsolatedDirectTransport(registration)).IsTrue();
        await Assert.That(IsCookieIsolatedDirectTransport(mutated)).IsFalse();
    }

    private static async Task AssertDirectHttpClientBoundaries(
        string source,
        IReadOnlyCollection<string> expectedRegistrations)
    {
        var registrations = ReadDirectHttpClientRegistrations(source);
        foreach (var expected in expectedRegistrations)
        {
            await Assert.That(registrations.Count(registration =>
                registration.Contains(expected, StringComparison.Ordinal))).IsEqualTo(1);
        }

        foreach (var registration in registrations)
        {
            await Assert.That(expectedRegistrations.Count(expected =>
                registration.Contains(expected, StringComparison.Ordinal))).IsEqualTo(1);
            await Assert.That(IsCookieIsolatedDirectTransport(registration)).IsTrue();
        }
    }

    private static IReadOnlyList<string> ReadDirectHttpClientRegistrations(string source)
    {
        const string registrationMarker = ".AddHttpClient";
        const string handlerMarker = ".ConfigurePrimaryHttpMessageHandler";
        List<int> starts = [];
        for (var start = source.IndexOf(registrationMarker, StringComparison.Ordinal);
             start >= 0;
             start = source.IndexOf(registrationMarker, start + registrationMarker.Length, StringComparison.Ordinal))
        {
            starts.Add(start);
        }

        List<string> registrations = [];
        for (var index = 0; index < starts.Count; index++)
        {
            var start = starts[index];
            var limit = index + 1 < starts.Count ? starts[index + 1] : source.Length;
            var handlerStart = source.IndexOf(handlerMarker, start, StringComparison.Ordinal);
            var handlerEnd = handlerStart < 0
                ? -1
                : source.IndexOf("});", handlerStart, StringComparison.Ordinal);
            if (handlerStart < 0 || handlerStart >= limit || handlerEnd < 0 || handlerEnd >= limit)
            {
                throw new InvalidOperationException("Every direct HttpClient must declare its primary handler inline.");
            }

            registrations.Add(source[start..(handlerEnd + 3)]);
        }

        return registrations;
    }

    private static bool IsCookieIsolatedDirectTransport(string registration) =>
        registration.Contains("new SocketsHttpHandler", StringComparison.Ordinal)
        && registration.Contains("UseCookies = false", StringComparison.Ordinal)
        && registration.Contains("AllowAutoRedirect = false", StringComparison.Ordinal)
        && !registration.Contains("UseCookies = true", StringComparison.Ordinal);

    private static string ReadMember(string source, string signature)
    {
        var signatureStart = source.IndexOf(signature, StringComparison.Ordinal);
        if (signatureStart < 0)
        {
            throw new InvalidOperationException($"Could not find imported member: {signature}");
        }

        var bodyStart = source.IndexOf('{', signatureStart);
        var depth = 0;
        for (var index = bodyStart; index < source.Length; index++)
        {
            depth += source[index] switch
            {
                '{' => 1,
                '}' => -1,
                _ => 0
            };

            if (depth == 0)
            {
                return source[signatureStart..(index + 1)];
            }
        }

        throw new InvalidOperationException($"Could not read imported member body: {signature}");
    }

    private static string CompactWhitespace(string value) =>
        string.Concat(value.Where(character => !char.IsWhiteSpace(character)));

    private static string ReadImportedSource(string relativePath)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Event.ControlPlane.slnx")))
        {
            directory = directory.Parent;
        }

        return directory is null
            ? throw new DirectoryNotFoundException("Could not locate the Control Plane repository root.")
            : File.ReadAllText(Path.Combine(directory.FullName, relativePath));
    }
}
