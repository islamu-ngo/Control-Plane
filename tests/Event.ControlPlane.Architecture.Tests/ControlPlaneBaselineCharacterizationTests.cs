// ABOUTME: Freezes the API business endpoint inventory plus migration and generated-contract hashes.
// ABOUTME: Guards only the 17 API business endpoint modules and the checked contract baselines.

using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Event.ControlPlane.Architecture.Tests;

public sealed class ControlPlaneBaselineCharacterizationTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();
    private static readonly string DefaultManifestPath = Path.Combine(
        RepositoryRoot,
        "tests/Event.ControlPlane.Architecture.Tests/Fixtures/task-1-control-plane-structure-mvc-alignment.hashes.txt");

    private static readonly string[] PlannedStructuralSplitBaselines =
    [
        "src/Event.ControlPlane.Domain/Accounts/Accounts.cs",
        "src/Event.ControlPlane.Domain/Accounts/OperatorAccounts.cs",
        "src/Event.ControlPlane.Domain/Common/DomainConventions.cs",
        "src/Event.ControlPlane.Domain/Deployments/Deployments.cs",
        "src/Event.ControlPlane.Domain/Evidence/Evidence.cs",
        "src/Event.ControlPlane.Domain/Messaging/Messaging.cs",
        "src/Event.ControlPlane.Domain/Observability/Observability.cs",
        "src/Event.ControlPlane.Domain/Onboarding/ClientOnboarding.cs",
        "src/Event.ControlPlane.Domain/Onboarding/CustomerProvisioningPolicy.cs",
        "src/Event.ControlPlane.Domain/Operations/ProvisioningOperation.cs",
        "src/Event.ControlPlane.Domain/Registration/Registration.cs",
        "src/Event.ControlPlane.Application/Infrastructure/ProviderClients.cs",
        "src/Event.ControlPlane.Application/Persistence/RepositoryPorts.cs",
        "src/Event.ControlPlane.Application/Security/CredentialStores.cs",
        "src/Event.ControlPlane.Application/Features/Customers/CustomerAccountFeature.cs",
        "src/Event.ControlPlane.Application/Features/ManagedInstances/ManagedEventInstanceFeature.cs",
        "src/Event.ControlPlane.Application/Features/Onboarding/ClientOnboardingContracts.cs",
        "src/Event.ControlPlane.Application/Features/Partners/PartnerAccountFeature.cs",
        "src/Event.ControlPlane.Application/Features/Support/SupportGrantFeature.cs",
        "src/Event.ControlPlane.Persistence/Configurations/AccountConfigurations.cs",
        "src/Event.ControlPlane.Persistence/Repositories/ControlPlaneRepositories.cs",
        "src/Event.ControlPlane.Infrastructure/Observability/ProviderTelemetryHandlers.cs"
    ];

    private static readonly IReadOnlyDictionary<string, string> DocumentedHandwrittenExceptions =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["src/Event.ControlPlane.Domain/Accounts/BootstrapProof.cs"] = "aggregate and its lifecycle enum",
            ["src/Event.ControlPlane.Domain/Deployments/DeploymentAxes.cs"] = "paired deployment-axis enums",
            ["src/Event.ControlPlane.Domain/Deployments/EventDeploymentRevision.cs"] = "revision and its lifecycle enum",
            ["src/Event.ControlPlane.Domain/Infrastructure/InfrastructureConnection.cs"] = "aggregate and provider/state enums",
            ["src/Event.ControlPlane.Domain/Infrastructure/ManagedInstanceProviderResourceBinding.cs"] = "binding and provider-state value types",
            ["src/Event.ControlPlane.Domain/Onboarding/ClientFulfillmentSelection.cs"] = "one fulfillment choice and its alternatives",
            ["src/Event.ControlPlane.Domain/Onboarding/ClientOnboardingTenantPreview.cs"] = "preview and its embedded tenant projection",
            ["src/Event.ControlPlane.Domain/Onboarding/CustomerProvisioningProfileRevision.cs"] = "revision and lifecycle enum",
            ["src/Event.ControlPlane.Domain/Operations/DeploymentProviderResource.cs"] = "provider resource and status enum",
            ["src/Event.ControlPlane.Domain/Support/SupportGrant.cs"] = "grant and tightly coupled audit/state types",
            ["src/Event.ControlPlane.Domain/Webhooks/OutboundWebhookPublication.cs"] = "publication and delivery state",
            ["src/Event.ControlPlane.Application/Features/Deployments/ActivePartnerDeploymentAccess.cs"] = "access service and private access contexts",
            ["src/Event.ControlPlane.Application/Features/Deployments/EventDeploymentPreviewBuilder.cs"] = "builder and private observation input",
            ["src/Event.ControlPlane.Application/Features/ManagedInstances/ActivePartnerManagedInstanceAccess.cs"] = "access service and private access contexts",
            ["src/Event.ControlPlane.Application/Features/Operations/ProvisioningOperationProcessor.cs"] = "intentional partial workflow processor and step outcome",
            ["src/Event.ControlPlane.Infrastructure/Coolify/CoolifyAuthenticationHandler.cs"] = "handler and handler-specific options",
            ["src/Event.ControlPlane.Infrastructure/Coolify/CoolifyClient.cs"] = "client and provider-specific exception",
            ["src/Event.ControlPlane.Infrastructure/Coolify/CoolifyResponseLimitHandler.cs"] = "handler and handler-specific options",
            ["src/Event.ControlPlane.Persistence/ControlPlaneExclusiveOperationLock.cs"] = "lock implementation and acquisition result"
        };

    [Test]
    public async Task HandwrittenMultiPrimaryTypeFiles_MatchTheCharacterizedInventoryAndExceptions()
    {
        var inventory = HandwrittenMultiPrimaryTypeInventory();
        var canonicalInventory = string.Join(
            '\n',
            inventory.Select(item => $"{item.Value} {item.Key}")) + "\n";

        await Assert.That(inventory).Count().IsEqualTo(97);
        await Assert.That(HashBytes(Encoding.UTF8.GetBytes(canonicalInventory)))
            .IsEqualTo("7417e882d0276891c01a5be58b4b32f2da62b956c46a5225d32cf413b12e9794");
        await Assert.That(PlannedStructuralSplitBaselines.Where(path => !inventory.ContainsKey(path)))
            .IsEmpty();
        await Assert.That(DocumentedHandwrittenExceptions.Keys.Where(path => !inventory.ContainsKey(path)))
            .IsEmpty();
        await Assert.That(DocumentedHandwrittenExceptions.Values.All(reason => !string.IsNullOrWhiteSpace(reason)))
            .IsTrue();
        await Assert.That(inventory.Keys.Any(path => path.Contains("/Migrations/", StringComparison.Ordinal)))
            .IsFalse();
        await Assert.That(inventory.Keys.Any(path => path.EndsWith(".g.cs", StringComparison.Ordinal)
            || path.EndsWith(".Designer.cs", StringComparison.Ordinal)))
            .IsFalse();
    }

    [Test]
    public async Task BusinessEndpointExtensionModules_AreExactlySeventeenAndExcludeHostLayerEndpoint()
    {
        var expected = new[]
        {
            "src/Event.ControlPlane.API/Authentication/OperatorAuthorityEndpointExtensions.cs",
            "src/Event.ControlPlane.API/Customers/CustomerEndpointExtensions.cs",
            "src/Event.ControlPlane.API/Customers/CustomerProvisioningProfileEndpointExtensions.cs",
            "src/Event.ControlPlane.API/Deployments/EventDeploymentEndpointExtensions.cs",
            "src/Event.ControlPlane.API/Evidence/EvidenceEndpointExtensions.cs",
            "src/Event.ControlPlane.API/Fleet/FleetEndpointExtensions.cs",
            "src/Event.ControlPlane.API/Initialization/ControlPlaneInitializationEndpointExtensions.cs",
            "src/Event.ControlPlane.API/Infrastructure/CoolifyConnectionEndpointExtensions.cs",
            "src/Event.ControlPlane.API/Infrastructure/CoolifyDiscoveryEndpointExtensions.cs",
            "src/Event.ControlPlane.API/ManagedInstances/ManagedEventInstanceEndpointExtensions.cs",
            "src/Event.ControlPlane.API/ManagedInstances/ProviderReconciliationEndpointExtensions.cs",
            "src/Event.ControlPlane.API/Onboarding/ClientOnboardingEndpointExtensions.cs",
            "src/Event.ControlPlane.API/Onboarding/WebhookPortalEndpointExtensions.cs",
            "src/Event.ControlPlane.API/Operations/ProvisioningOperationEndpointExtensions.cs",
            "src/Event.ControlPlane.API/Operators/OperatorAdministrationEndpointExtensions.cs",
            "src/Event.ControlPlane.API/Partners/PartnerEndpointExtensions.cs",
            "src/Event.ControlPlane.API/Support/SupportGrantEndpointExtensions.cs"
        };

        var inventory = Directory.EnumerateFiles(
                Path.Combine(RepositoryRoot, "src/Event.ControlPlane.API"),
                "*EndpointExtensions.cs",
                SearchOption.AllDirectories)
            .Select(RelativePath)
            .Order(StringComparer.Ordinal)
            .ToArray();

        await Assert.That(inventory).IsEquivalentTo(expected.Order(StringComparer.Ordinal));
        await Assert.That(inventory).DoesNotContain("src/Event.ControlPlane.Blazor/Endpoints/ControlPlaneAuthEndpointExtensions.cs");
        await Assert.That(inventory).Count().IsEqualTo(17);
    }

    [Test]
    public async Task MigrationAndGeneratedContractArtifacts_MatchRecordedHashes()
    {
        var expected = ReadManifest(ManifestPath());
        var actual = ComputeManifest();

        await Assert.That(actual.Keys.Order(StringComparer.Ordinal))
            .IsEquivalentTo(expected.Keys.Order(StringComparer.Ordinal));

        foreach (var path in expected.Keys)
        {
            await Assert.That(actual[path]).IsEqualTo(expected[path]);
        }
    }

    private static SortedDictionary<string, int> HandwrittenMultiPrimaryTypeInventory()
    {
        var roots = new[]
        {
            "src/Event.ControlPlane.Domain",
            "src/Event.ControlPlane.Application",
            "src/Event.ControlPlane.Persistence",
            "src/Event.ControlPlane.Infrastructure"
        };
        var inventory = new SortedDictionary<string, int>(StringComparer.Ordinal);

        foreach (var root in roots)
        {
            foreach (var path in Directory.EnumerateFiles(
                         Path.Combine(RepositoryRoot, root),
                         "*.cs",
                         SearchOption.AllDirectories))
            {
                var relativePath = RelativePath(path);
                if (relativePath.Contains("/Migrations/", StringComparison.Ordinal)
                    || relativePath.EndsWith(".g.cs", StringComparison.Ordinal)
                    || relativePath.EndsWith(".Designer.cs", StringComparison.Ordinal))
                {
                    continue;
                }

                var primaryTypeCount = TopLevelTypePattern().Matches(File.ReadAllText(path)).Count;
                if (primaryTypeCount > 1)
                {
                    inventory.Add(relativePath, primaryTypeCount);
                }
            }
        }

        return inventory;
    }

    private static Dictionary<string, string> ComputeManifest()
    {
        var files = Directory.EnumerateFiles(
                Path.Combine(RepositoryRoot, "src/Event.ControlPlane.Persistence/Migrations"),
                "*.cs",
                SearchOption.AllDirectories)
            .Concat(new[]
            {
                Path.Combine(RepositoryRoot, "src/Event.ControlPlane.API/schemas/openapi.json"),
                Path.Combine(RepositoryRoot, "src/Event.ControlPlane.Blazor/Clients/ControlPlaneApiClient.g.cs"),
                Path.Combine(RepositoryRoot, "src/Event.ControlPlane.Infrastructure/Coolify/Generated/CoolifyApiClient.g.cs")
            })
            .Select(path => Path.GetRelativePath(RepositoryRoot, path).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToArray();

        return files.ToDictionary(Relative => Relative, HashOf, StringComparer.Ordinal);
    }

    private static Dictionary<string, string> ReadManifest(string path)
    {
        var manifest = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in File.ReadLines(path))
        {
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith("#", StringComparison.Ordinal))
            {
                continue;
            }

            var separator = line.IndexOf("  ", StringComparison.Ordinal);
            if (separator < 0)
            {
                throw new InvalidOperationException($"Malformed manifest line: {line}");
            }

            var hash = line[..separator];
            var relativePath = line[(separator + 2)..];
            manifest.Add(relativePath, hash);
        }

        return manifest;
    }

    private static string HashOf(string relativePath)
    {
        var bytes = File.ReadAllBytes(Path.Combine(RepositoryRoot, relativePath));
        return HashBytes(bytes);
    }

    private static string HashBytes(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static string ManifestPath() =>
        Environment.GetEnvironmentVariable("CONTROL_PLANE_TASK1_HASH_MANIFEST") is { Length: > 0 } overridePath
            ? Path.GetFullPath(overridePath)
            : DefaultManifestPath;

    private static string RelativePath(string path) =>
        Path.GetRelativePath(RepositoryRoot, path).Replace('\\', '/');

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Event.ControlPlane.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new DirectoryNotFoundException("Could not locate Event.ControlPlane.slnx.");
    }

    private static Regex TopLevelTypePattern() =>
        new(
            @"^(?:(?:public|internal|file|private|protected|sealed|abstract|static|partial|readonly|ref|unsafe)\s+)*(?:class|record(?:\s+(?:class|struct))?|struct|interface|enum)\s+[A-Za-z_]",
            RegexOptions.Multiline | RegexOptions.CultureInvariant);
}
