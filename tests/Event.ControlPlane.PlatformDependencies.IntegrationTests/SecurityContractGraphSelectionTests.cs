// ABOUTME: Locks the full private AppHost graph used by the real BFF authority security contract.
// ABOUTME: Ensures the isolated test mode includes migrations and production hosts before startup.

using System.Net;
using System.Net.Sockets;
using System.Text;
using Aspire.Hosting.Testing;

namespace Event.ControlPlane.PlatformDependencies.IntegrationTests;

public sealed class SecurityContractGraphSelectionTests
{
    [Test]
    public async Task SecurityContractModeIncludesTheFullPrivateRuntimeAndReceiver()
    {
        var stateRoot = Path.Combine(
            Path.GetTempPath(),
            nameof(SecurityContractGraphSelectionTests),
            Guid.CreateVersion7().ToString("N"));
        var builder = await DistributedApplicationTestingBuilder
            .CreateAsync<Projects.Event_ControlPlane_AppHost>(
            [
                "SecurityContractFullGraph=true",
                $"SecurityContractStateRoot={stateRoot}",
                "SecurityContractApiProxyUrl=http://127.0.0.1:45001/"
            ]);
        string[] resources = builder.Resources.Select(resource => resource.Name).ToArray();

        await Assert.That(resources).Contains("control-plane-migrationservice");
        await Assert.That(resources).Contains("control-plane-api");
        await Assert.That(resources).Contains("control-plane-blazor");
        await Assert.That(resources).Contains("keycloak");
        await Assert.That(resources).Contains("postgres");
        await Assert.That(resources).Contains("cerbos-authorization");
        await Assert.That(resources).Contains("svix");
        await Assert.That(resources).Contains("svix-receiver");
    }

    [Test]
    public async Task SecurityContractProxy_RejectsNonLoopbackConfiguration()
    {
        var stateRoot = Path.Combine(Path.GetTempPath(), Guid.CreateVersion7().ToString("N"));

        await Assert.That(async () => await DistributedApplicationTestingBuilder
                .CreateAsync<Projects.Event_ControlPlane_AppHost>(
                [
                    "SecurityContractFullGraph=true",
                    $"SecurityContractStateRoot={stateRoot}",
                    "SecurityContractApiProxyUrl=http://example.com:45001/"
                ]))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task SecurityContractProxy_CannotAlterTheOrdinaryGraph()
    {
        await Assert.That(async () => await DistributedApplicationTestingBuilder
                .CreateAsync<Projects.Event_ControlPlane_AppHost>(
                [
                    "PlatformDependenciesOnly=true",
                    "SecurityContractApiProxyUrl=http://127.0.0.1:45001/"
                ]))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task ResourceCommandDiagnostics_FingerprintWithoutRetainingRawMessages()
    {
        const string rawMessage = "DCP command failed at /private/path?token=plaintext-canary";
        ResourceCommandMessageEvidence evidence = RealKeycloakFixture.FingerprintCommandMessage(
            rawMessage);

        await Assert.That(evidence.Classification).IsEqualTo("dcp-failure");
        await Assert.That(evidence.Length).IsEqualTo(rawMessage.Length);
        await Assert.That(evidence.Sha256.Length).IsEqualTo(64);
        await Assert.That(evidence.ToString()).DoesNotContain("private/path");
        await Assert.That(evidence.ToString()).DoesNotContain("plaintext-canary");
    }

    [Test]
    public async Task FullAuthorityFailureDiagnostics_RetainOnlyAllowlistedStageAndType()
    {
        var exception = new InvalidOperationException("plaintext-canary");
        string[] allowlistedStages =
        [
            "api-relay-outage",
            "keycloak-network-pre-health-200",
            "keycloak-network-blocked-health-503",
            "keycloak-network-authority-denied",
            "keycloak-network-recovered-health-200",
            "keycloak-network-authority-restored",
            "keycloak-provider-down-direct",
            "keycloak-pre-health-200",
            "keycloak-down-health-503",
            "keycloak-authority-denied",
            "keycloak-provider-up-direct",
            "keycloak-recovered-health-200",
            "keycloak-authority-restored"
        ];

        foreach (string stage in allowlistedStages)
        {
            string safe = KeycloakSecurityContractTests.FormatFullAuthorityFailure(
                stage,
                exception);

            await Assert.That(safe)
                .IsEqualTo(
                    $"SAFE_TASK11 FailureStage={stage}; FailureType=InvalidOperationException; "
                    + "FailureStatus=none");
            await Assert.That(safe).DoesNotContain("plaintext-canary");
        }

        string unknown = KeycloakSecurityContractTests.FormatFullAuthorityFailure(
            "attacker-controlled",
            exception);

        await Assert.That(unknown).Contains("FailureStage=unclassified");
        await Assert.That(unknown).DoesNotContain("attacker-controlled");
    }

    [Test]
    public async Task FullAuthorityFailureDiagnostics_RetainOnlyNumericHealthStatus()
    {
        var healthy = new KeycloakSecurityContractTests.BffHealthBoundaryException(
            HttpStatusCode.ServiceUnavailable,
            3,
            HttpStatusCode.OK,
            "plaintext-canary");
        var unreachable = new KeycloakSecurityContractTests.BffHealthBoundaryException(
            HttpStatusCode.ServiceUnavailable,
            3,
            null,
            "plaintext-canary");

        string healthyEvidence = KeycloakSecurityContractTests.FormatFullAuthorityFailure(
            "keycloak-down-health-503",
            healthy);
        string unreachableEvidence = KeycloakSecurityContractTests.FormatFullAuthorityFailure(
            "keycloak-down-health-503",
            unreachable);

        await Assert.That(healthyEvidence)
            .IsEqualTo(
                "SAFE_TASK11 FailureStage=keycloak-down-health-503; "
                + "FailureType=BffHealthBoundaryException; FailureStatus=200");
        await Assert.That(unreachableEvidence).EndsWith("FailureStatus=none");
        await Assert.That(healthyEvidence).DoesNotContain("plaintext-canary");
        await Assert.That(unreachableEvidence).DoesNotContain("plaintext-canary");
    }

    [Test]
    public async Task OidcDiscoveryBoundary_UsesFreshCookieLessRequestsAndAcceptsUnavailability()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        string authority = $"http://127.0.0.1:{port}/realms/test";

        Task<string> successRequest = RespondOnceAsync(
            listener,
            "200 OK",
            deadline.Token);
        await KeycloakSecurityContractTests.AssertOidcDiscoveryAvailabilityAsync(
            authority,
            expectedAvailable: true);
        string successHeaders = await successRequest;
        await Assert.That(successHeaders)
            .StartsWith("GET /realms/test/.well-known/openid-configuration HTTP/1.1");
        await Assert.That(successHeaders).DoesNotContain("Cookie:");

        Task<string> unavailableRequest = RespondOnceAsync(
            listener,
            "503 Service Unavailable",
            deadline.Token);
        await KeycloakSecurityContractTests.AssertOidcDiscoveryAvailabilityAsync(
            authority,
            expectedAvailable: false);
        await unavailableRequest;

        listener.Stop();
        await KeycloakSecurityContractTests.AssertOidcDiscoveryAvailabilityAsync(
            authority,
            expectedAvailable: false);
    }

    [Test]
    public async Task FullAuthorityBff_UsesRelayWhileAdministrativeCallsStayDirect()
    {
        string source = await File.ReadAllTextAsync(Path.Combine(
            FindRepositoryRoot(),
            "tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/KeycloakSecurityContractTests.cs"));
        int fullAuthorityStart = source.IndexOf(
            "RealKeycloak_EnforcesPrivateHumanAuthorityAndFailClosedSessions",
            StringComparison.Ordinal);
        int nextMethod = source.IndexOf(
            "private static async Task<BlazorLogin>",
            fullAuthorityStart,
            StringComparison.Ordinal);
        string fullAuthority = source[fullAuthorityStart..nextMethod];

        await Assert.That(fullAuthority).Contains(
            "new RealBlazorFactory(\n                    platform.Authority,\n                    platform.BffApiBaseUri");
        await Assert.That(fullAuthority).Contains(
            "AssertBootstrapOwnerAsync(\n                    apiEndpoint");
        await Assert.That(fullAuthority).Contains(
            "AssertOwnerAuthorityAsync(apiEndpoint");
        await Assert.That(fullAuthority).Contains("GrantOperatorRoleAsync(");
        await Assert.That(fullAuthority).Contains("RevokeOperatorRoleAsync(");
        await Assert.That(fullAuthority).DoesNotContain("DisableOperatorAsync(");
        await Assert.That(fullAuthority).DoesNotContain("EnableOperatorAsync(");
    }

    [Test]
    public async Task OidcNetworkOutage_UsesAStillUsableTokenAndPreservesTheOriginalSession()
    {
        string source = await File.ReadAllTextAsync(Path.Combine(
            FindRepositoryRoot(),
            "tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/KeycloakSecurityContractTests.cs"));
        int helperStart = source.IndexOf(
            "AssertOidcNetworkOutageAndRecoveryAsync(",
            source.IndexOf("private static async Task AssertOidcNetworkOutageAndRecoveryAsync", StringComparison.Ordinal),
            StringComparison.Ordinal);
        int helperEnd = source.IndexOf(
            "internal static async Task AssertOidcDiscoveryAvailabilityAsync",
            helperStart,
            StringComparison.Ordinal);
        string helper = source[helperStart..helperEnd];

        await Assert.That(helper).Contains("tokens.GetAccessTokenAsync(");
        await Assert.That(helper).Contains("persistedDenial");
        await Assert.That(helper).Contains("restoredSessionKey");
        await Assert.That(helper).Contains("originalAccessToken");
        await Assert.That(helper).DoesNotContain("ExpireAccessToken(");
        await Assert.That(source).Contains(
            "RealOidcNetworkBlock_PreservesOriginalTicketAndRestoresAuthority");
    }

    [Test]
    public async Task SecurityContractFullGraph_RequiresTheLoopbackProxy()
    {
        var stateRoot = Path.Combine(Path.GetTempPath(), Guid.CreateVersion7().ToString("N"));

        await Assert.That(async () => await DistributedApplicationTestingBuilder
                .CreateAsync<Projects.Event_ControlPlane_AppHost>(
                [
                    "SecurityContractFullGraph=true",
                    $"SecurityContractStateRoot={stateRoot}"
                ]))
            .Throws<InvalidOperationException>();
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? current = new(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "Event.ControlPlane.slnx")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Repository root was not found.");
    }

    internal static async Task<string> RespondOnceAsync(
        TcpListener listener,
        string status,
        CancellationToken cancellationToken)
    {
        using TcpClient client = await listener.AcceptTcpClientAsync(cancellationToken);
        NetworkStream stream = client.GetStream();
        var request = new MemoryStream();
        var buffer = new byte[4_096];
        while (true)
        {
            int count = await stream.ReadAsync(buffer, cancellationToken);
            if (count == 0)
            {
                break;
            }

            request.Write(buffer, 0, count);
            if (Encoding.ASCII.GetString(request.ToArray())
                .Contains("\r\n\r\n", StringComparison.Ordinal))
            {
                break;
            }
        }

        byte[] response = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {status}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(response, cancellationToken);
        return Encoding.ASCII.GetString(request.ToArray());
    }
}
