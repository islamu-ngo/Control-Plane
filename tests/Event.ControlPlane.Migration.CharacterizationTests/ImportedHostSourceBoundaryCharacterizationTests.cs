// ABOUTME: Characterizes adapter and BFF behavior at the intact imported host source boundary.
// ABOUTME: Locks migration-critical mappings and auth composition without importing missing public helper projects.

namespace Event.ControlPlane.Migration.CharacterizationTests;

public sealed class ImportedHostSourceBoundaryCharacterizationTests
{
    [Test]
    public async Task ApiAdapter_SuccessPathsPreserveTypedResultsAndHalLinks()
    {
        var adapter = ReadImportedSource("src/Event.ControlPlane.Blazor/Services/ControlPlaneApiAdapter.cs");
        string[] expectedSuccessContracts =
        [
            "return ControlPlaneResult.Success(new ControlPlaneOverview(",
            "return ControlPlaneResult.Success(new ControlPlaneTenantList(",
            "return ControlPlaneResult.Success(new ControlPlaneDomainList(",
            "return ControlPlaneResult.Success(new ControlPlaneOperations(",
            "return ControlPlaneResult.Success(new ControlPlaneDeploymentModeRunbook(",
            "return ControlPlaneResult.Success(map(response));",
            "? ControlPlaneCommandResult.Succeeded(response.Message ?? successMessage)",
            "MapLinks(overview._links)",
            "MapLinks(tenants._links)",
            "MapLinks(domains._links)",
            "MapLinks(operations._links)"
        ];

        foreach (var contract in expectedSuccessContracts)
        {
            await Assert.That(adapter).Contains(contract);
        }
    }

    [Test]
    public async Task ApiAdapter_QueryFailuresPreserveEveryImportedStatusMapping()
    {
        var adapter = ReadImportedSource("src/Event.ControlPlane.Blazor/Services/ControlPlaneApiAdapter.cs");
        var apiFailure = ReadMember(adapter, "private ControlPlaneResult<T> ApiFailure<T>(ApiException ex)");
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
            await Assert.That(apiFailure).Contains(
                $"{statuses} => (ControlPlaneResultKind.{kind}, \"{code}\"");
        }

        await Assert.That(apiFailure).Contains(
            "_ => (ControlPlaneResultKind.Failed, \"control_plane_api_failed\"");
        await Assert.That(apiFailure).Contains("new ControlPlaneProblem(code, message, ex.StatusCode)");
    }

    [Test]
    public async Task ApiAdapter_CommandFailuresPreserveEveryImportedStatusMapping()
    {
        var adapter = ReadImportedSource("src/Event.ControlPlane.Blazor/Services/ControlPlaneApiAdapter.cs");
        var commandFailure = ReadMember(adapter, "private ControlPlaneCommandResult CommandFailure(ApiException ex)");
        (string Statuses, string Code)[] expectedMappings =
        [
            ("400 or 422", "control_plane_api_validation_failed"),
            ("401", "control_plane_api_unauthenticated"),
            ("403", "control_plane_api_forbidden"),
            ("404", "control_plane_api_not_found"),
            ("409", "control_plane_api_conflict"),
            ("429", "control_plane_api_rate_limited"),
            ("502 or 503 or 504", "control_plane_api_unavailable")
        ];

        foreach (var (statuses, code) in expectedMappings)
        {
            await Assert.That(commandFailure).Contains($"{statuses} => (\"{code}\"");
        }

        await Assert.That(commandFailure).Contains("_ => (\"control_plane_api_failed\"");
        await Assert.That(commandFailure).Contains("ControlPlaneCommandResult.Failed(message, code, ex.StatusCode)");
    }

    [Test]
    public async Task ApiAdapter_UnexpectedFailuresRemainUnavailableAndCancellationStillEscapes()
    {
        var adapter = ReadImportedSource("src/Event.ControlPlane.Blazor/Services/ControlPlaneApiAdapter.cs");
        var unexpectedFailure = ReadMember(adapter, "private ControlPlaneResult<T> UnexpectedFailure<T>(Exception ex)");

        await Assert.That(unexpectedFailure).Contains("ControlPlaneResultKind.Unavailable");
        await Assert.That(unexpectedFailure).Contains("\"control_plane_api_unavailable\"");
        await Assert.That(adapter).Contains("catch (OperationCanceledException)");
        await Assert.That(adapter).Contains("throw;");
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
    public async Task BffComposition_PreservesCookieSessionBearerForwardingAndLogoutBoundary()
    {
        var program = ReadImportedSource("src/Event.ControlPlane.Blazor/Program.cs");
        var layout = ReadImportedSource(
            "src/Event.ControlPlane.Blazor/Components/Layout/ControlPlaneLayout.razor");
        var sessionHandler = ReadImportedSource(
            "src/Event.ControlPlane.Blazor/Services/ControlPlaneBffCookieSessionHandler.cs");

        await Assert.That(program).Contains("AddEventBffHosting(");
        await Assert.That(program).Contains("AddEventBffKeycloakAuthentication(");
        await Assert.That(program).Contains("EventBffHostProfile.ControlPlane");
        await Assert.That(program).Contains("AddScoped<IEventBffCookieSessionHandler, ControlPlaneBffCookieSessionHandler>()");
        await Assert.That(program).Contains("AddTransient<EventBffBearerForwardingHandler>()");
        await Assert.That(program).Contains(".AddHttpMessageHandler<EventBffBearerForwardingHandler>()");
        await Assert.That(program.Split("UseCookies = false").Length - 1).IsEqualTo(2);
        await Assert.That(program).Contains("app.UseAuthentication();");
        await Assert.That(program).Contains("app.UseAuthorization();");
        await Assert.That(program).Contains("app.MapEventBffAuthEndpoints();");
        await Assert.That(layout).Contains("href=\"/auth/signout\"");
        await Assert.That(sessionHandler).Contains("IEventBffCookieSessionHandler");
        await Assert.That(sessionHandler).Contains("OnSigningInAsync(CookieSigningInContext context)");
        await Assert.That(sessionHandler).Contains("OnTokenRefreshSucceededAsync(");
        await Assert.That(sessionHandler).Contains("properties?.GetTokenValue(\"access_token\")");
        await Assert.That(sessionHandler).Contains("new AuthenticationHeaderValue(\"Bearer\", bearerValue)");
        await Assert.That(sessionHandler).Contains("ReplaceAdminClaims(principal, authority)");
    }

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
