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

    private static readonly string[] CompletedStructuralSplitBaselines =
    [
        "src/Event.ControlPlane.Persistence/Configurations/AccountConfigurations.cs",
        "src/Event.ControlPlane.Persistence/Repositories/ControlPlaneRepositories.cs",
        "src/Event.ControlPlane.Infrastructure/Observability/ProviderTelemetryHandlers.cs"
    ];

    private static readonly IReadOnlyDictionary<string, string> DocumentedHandwrittenExceptions =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["src/Event.ControlPlane.Domain/Accounts/BootstrapProof.cs"] = "aggregate and its lifecycle enum",
            ["src/Event.ControlPlane.Domain/Deployments/DeploymentAxes.cs"] = "paired deployment-axis enums",
            ["src/Event.ControlPlane.Domain/Deployments/EventDeploymentSpecification.cs"] = "immutable deployment specification with its settings, axes, and compatibility guards",
            ["src/Event.ControlPlane.Domain/Deployments/EventDeploymentRevision.cs"] = "revision and its lifecycle enum",
            ["src/Event.ControlPlane.Domain/Evidence/AuditEntry.cs"] = "audit entry and its tightly coupled action and outcome enums",
            ["src/Event.ControlPlane.Domain/Infrastructure/InfrastructureConnection.cs"] = "aggregate and provider/state enums",
            ["src/Event.ControlPlane.Domain/Infrastructure/ManagedInstanceProviderResourceBinding.cs"] = "binding and provider-state value types",
            ["src/Event.ControlPlane.Domain/Messaging/IdempotencyRecord.cs"] = "record and its lifecycle enum",
            ["src/Event.ControlPlane.Domain/Messaging/OutboxMessage.cs"] = "message and its lifecycle enum",
            ["src/Event.ControlPlane.Domain/Observability/BackupSnapshot.cs"] = "snapshot and its lifecycle enum",
            ["src/Event.ControlPlane.Domain/Observability/Incident.cs"] = "incident and its severity and lifecycle enums",
            ["src/Event.ControlPlane.Domain/Observability/IncidentTimelineEntry.cs"] = "timeline entry and its event-kind enum",
            ["src/Event.ControlPlane.Domain/Observability/InstanceSnapshot.cs"] = "snapshot and its health enum",
            ["src/Event.ControlPlane.Domain/Onboarding/ClientFulfillmentSelection.cs"] = "one fulfillment choice and its alternatives",
            ["src/Event.ControlPlane.Domain/Onboarding/ClientOnboardingOrder.cs"] = "order and its lifecycle enum",
            ["src/Event.ControlPlane.Domain/Onboarding/ClientOnboardingOrderEvent.cs"] = "order event and its kind enum",
            ["src/Event.ControlPlane.Domain/Onboarding/ClientOnboardingTenantPreview.cs"] = "preview and its embedded tenant projection",
            ["src/Event.ControlPlane.Domain/Onboarding/CustomerProvisioningProfileRevision.cs"] = "revision and lifecycle enum",
            ["src/Event.ControlPlane.Domain/Onboarding/EventTenantInitialSetting.cs"] = "setting and its value-kind enum",
            ["src/Event.ControlPlane.Domain/Onboarding/ManagedTenantBinding.cs"] = "binding and its lifecycle enum",
            ["src/Event.ControlPlane.Domain/Operations/DeploymentProviderResource.cs"] = "provider resource and status enum",
            ["src/Event.ControlPlane.Domain/Operations/OperationAttempt.cs"] = "attempt and its lifecycle enum",
            ["src/Event.ControlPlane.Domain/Operations/ProvisioningOperation.cs"] = "aggregate and its lifecycle, kind, and trigger enums",
            ["src/Event.ControlPlane.Domain/Registration/MachineCredentialMetadata.cs"] = "credential metadata and its purpose and lifecycle enums",
            ["src/Event.ControlPlane.Domain/Registration/RegistrationChallenge.cs"] = "challenge and its tightly coupled registration enums",
            ["src/Event.ControlPlane.Domain/Support/SupportGrant.cs"] = "grant and tightly coupled audit/state types",
            ["src/Event.ControlPlane.Domain/Webhooks/OutboundWebhookPublication.cs"] = "publication and delivery state",
            ["src/Event.ControlPlane.Application/Abstractions/ExecutionContext.cs"] = "execution-context ports with their actor profile and request-context keys",
            ["src/Event.ControlPlane.Application/Authorization/AuthorizationContracts.cs"] = "authorization request marker and its boundary exception",
            ["src/Event.ControlPlane.Application/Authorization/AuthorizationResourceFactsResolver.cs"] = "catalog facts contributor adapter and its coordinating resolver",
            ["src/Event.ControlPlane.Application/Authorization/CerbosAuthorizationContext.cs"] = "resource-facts contribution result and provider-neutral context mapper",
            ["src/Event.ControlPlane.Application/Authorization/CerbosAuthorizationContracts.cs"] = "Cerbos decision port with its request, result, and outcome contracts",
            ["src/Event.ControlPlane.Application/Authorization/CerbosHalAuthorizationService.cs"] = "batched HAL decision service with its candidate and result contracts",
            ["src/Event.ControlPlane.Application/Authorization/PartnerMachineAuthorizationContracts.cs"] = "partner-machine permission, scope, and authorized-request contract",
            ["src/Event.ControlPlane.Application/Common/Pagination.cs"] = "pagination request and result pair",
            ["src/Event.ControlPlane.Application/Features/Customers/CustomerOperationsSummaryFeature.cs"] = "single customer-operations summary query slice with its views and validator",
            ["src/Event.ControlPlane.Application/Features/Deployments/ActivePartnerDeploymentAccess.cs"] = "access service and private access contexts",
            ["src/Event.ControlPlane.Application/Features/Deployments/DeploymentPreviewContracts.cs"] = "cohesive deployment-preview request and response contract family",
            ["src/Event.ControlPlane.Application/Features/Deployments/EventDeploymentPreviewBuilder.cs"] = "builder and private observation input",
            ["src/Event.ControlPlane.Application/Features/Deployments/EventDeploymentPreviewValidators.cs"] = "deployment-preview validator family with its shared identifier rule",
            ["src/Event.ControlPlane.Application/Features/Fleet/PartnerFleetListFeature.cs"] = "three fleet-list query slices sharing paging, specification, and result helpers",
            ["src/Event.ControlPlane.Application/Features/Initialization/ControlPlaneBootstrapService.cs"] = "bootstrap service with its operation-specific statuses and results",
            ["src/Event.ControlPlane.Application/Features/InfrastructureConnections/Requests/Commands/InfrastructureConnectionCommands.cs"] = "cohesive infrastructure-connection command family",
            ["src/Event.ControlPlane.Application/Features/InfrastructureConnections/Requests/Queries/CoolifyDiscoveryQueries.cs"] = "cohesive Coolify discovery query family",
            ["src/Event.ControlPlane.Application/Features/InfrastructureConnections/Validators/InfrastructureConnectionCommandValidators.cs"] = "cohesive infrastructure-connection validator family",
            ["src/Event.ControlPlane.Application/Features/ManagedInstances/ActivePartnerManagedInstanceAccess.cs"] = "access service and private access contexts",
            ["src/Event.ControlPlane.Application/Features/ManagedInstances/Contracts/ManagedEventInstanceContracts.cs"] = "cohesive managed-instance contract family",
            ["src/Event.ControlPlane.Application/Features/ManagedInstances/Contracts/ManagedInstanceRegistrationContracts.cs"] = "cohesive registration contract family",
            ["src/Event.ControlPlane.Application/Features/ManagedInstances/Contracts/ProviderReconciliationContracts.cs"] = "cohesive reconciliation contract family",
            ["src/Event.ControlPlane.Application/Features/ManagedInstances/ManagedEventInstanceListFeature.cs"] = "single managed-instance list query slice with its view and validator",
            ["src/Event.ControlPlane.Application/Features/ManagedInstances/ManagedEventInstanceStatusFeature.cs"] = "single managed-instance status command slice with its view and validator",
            ["src/Event.ControlPlane.Application/Features/ManagedInstances/Requests/Commands/ManagedEventInstanceCommands.cs"] = "cohesive managed-instance command family",
            ["src/Event.ControlPlane.Application/Features/ManagedInstances/Requests/Commands/ManagedInstanceRegistrationCommands.cs"] = "cohesive registration command family",
            ["src/Event.ControlPlane.Application/Features/ManagedInstances/Validators/ManagedEventInstanceValidators.cs"] = "cohesive managed-instance validator family",
            ["src/Event.ControlPlane.Application/Features/ManagedInstances/Validators/ManagedInstanceRegistrationValidators.cs"] = "registration validators and their private credential validator",
            ["src/Event.ControlPlane.Application/Features/ManagedInstances/Validators/ProviderReconciliationValidators.cs"] = "cohesive reconciliation validator family",
            ["src/Event.ControlPlane.Application/Features/Onboarding/ClientOnboardingContracts.cs"] = "hard-anchored onboarding transport contract family",
            ["src/Event.ControlPlane.Application/Features/Onboarding/ClientOnboardingTenantProvisioning.cs"] = "tenant-provisioning service and its preflight evidence",
            ["src/Event.ControlPlane.Application/Features/Onboarding/Contracts/ClientOnboardingHandlerContexts.cs"] = "cohesive private handler context family",
            ["src/Event.ControlPlane.Application/Features/Onboarding/Requests/Commands/ClientOnboardingCommands.cs"] = "cohesive onboarding command family",
            ["src/Event.ControlPlane.Application/Features/Onboarding/Requests/Queries/ClientOnboardingQueries.cs"] = "cohesive onboarding query family",
            ["src/Event.ControlPlane.Application/Features/Onboarding/Services/ClientOnboardingRequestCanonicalizer.cs"] = "canonicalizer and its private canonical input",
            ["src/Event.ControlPlane.Application/Features/Onboarding/ManagedTenantBindingFeature.cs"] = "single managed-tenant-binding query slice with its view",
            ["src/Event.ControlPlane.Application/Features/Operations/ManagedInstanceLifecycleSafety.cs"] = "lifecycle policy, evaluated gate, and evaluator",
            ["src/Event.ControlPlane.Application/Features/Operations/ManagedInstanceOperationFeature.cs"] = "paired restart and redeploy command slice with shared handler and validators",
            ["src/Event.ControlPlane.Application/Features/Operations/Contracts/ProvisioningOperationContracts.cs"] = "cohesive provisioning-operation contract family",
            ["src/Event.ControlPlane.Application/Features/Operations/ProvisioningOperationProcessor.cs"] = "intentional partial workflow processor and step outcome",
            ["src/Event.ControlPlane.Application/Features/Operations/Requests/Commands/ProvisioningOperationCommands.cs"] = "cohesive provisioning-operation command family",
            ["src/Event.ControlPlane.Application/Features/Operations/Validators/ProvisioningOperationValidators.cs"] = "cohesive provisioning-operation validator family",
            ["src/Event.ControlPlane.Application/Features/Operators/LastOwnerRecoveryService.cs"] = "last-owner recovery service with its request, status, and result contracts",
            ["src/Event.ControlPlane.Application/Persistence/IdempotencyService.cs"] = "idempotency service with its decision and result contracts",
            ["src/Event.ControlPlane.Application/Specifications/QuerySpecifications.cs"] = "query specification interface, ordering value, and immutable implementation",
            ["src/Event.ControlPlane.Application/Webhooks/ControlPlaneWebhookEventCatalog.cs"] = "closed webhook catalog with its exact definition, envelope, and data contracts",
            ["src/Event.ControlPlane.Application/Webhooks/ControlPlaneWebhookPublicationEnqueuer.cs"] = "publication enqueuer and its canonical payload",
            ["src/Event.ControlPlane.Application/Webhooks/OutboundWebhookPublicationOperations.cs"] = "operator publication query and mutation contracts",
            ["src/Event.ControlPlane.Application/Webhooks/ISvixMessagePublisher.cs"] = "sole Svix port with its protocol request, result, and outcome contracts",
            ["src/Event.ControlPlane.Application/Webhooks/PartnerWebhookPortalFeature.cs"] = "single webhook-portal command slice with its response view",
            ["src/Event.ControlPlane.Application/Webhooks/SvixAmbiguousAcceptanceContract.cs"] = "ambiguous-acceptance action, decision, and mapping contract",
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

        await Assert.That(inventory).Count().IsEqualTo(82);
        await Assert.That(HashBytes(Encoding.UTF8.GetBytes(canonicalInventory)))
            .IsEqualTo("19a5106ab237e086759b4822da6712ed360fed844794210f7e14be65388f4051");
        await Assert.That(CompletedStructuralSplitBaselines.Where(inventory.ContainsKey))
            .IsEmpty();
        await Assert.That(inventory.Keys)
            .IsEquivalentTo(DocumentedHandwrittenExceptions.Keys);
        await Assert.That(DocumentedHandwrittenExceptions.Values.All(reason => !string.IsNullOrWhiteSpace(reason)))
            .IsTrue();
        await Assert.That(inventory.Keys.Any(path => path.Contains("/Migrations/", StringComparison.Ordinal)))
            .IsFalse();
        await Assert.That(inventory.Keys.Any(path => path.EndsWith(".g.cs", StringComparison.Ordinal)
            || path.EndsWith(".Designer.cs", StringComparison.Ordinal)))
            .IsFalse();
    }

    [Test]
    public async Task SeventeenBusinessEndpointModulesAndEighteenMappings_AreReplacedByMvc()
    {
        var obsoleteModules = new[]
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
        var obsoleteMappings = new[]
        {
            "MapOperatorAuthorityEndpoint", "MapOperatorAdministrationEndpoints",
            "MapControlPlaneInitializationEndpoints", "MapPartnerEndpoints", "MapCustomerEndpoints",
            "MapFleetEndpoints", "MapEvidenceEndpoints", "MapCustomerProvisioningProfileEndpoints",
            "MapPartnerCustomerEndpoints", "MapClientOnboardingEndpoints", "MapWebhookPortalEndpoints",
            "MapEventDeploymentEndpoints", "MapManagedEventInstanceEndpoints",
            "MapProviderReconciliationEndpoints", "MapProvisioningOperationEndpoints",
            "MapSupportGrantEndpoints", "MapCoolifyConnectionEndpoints", "MapCoolifyDiscoveryEndpoints"
        };

        var inventory = Directory.EnumerateFiles(
                Path.Combine(RepositoryRoot, "src/Event.ControlPlane.API"),
                "*EndpointExtensions.cs",
                SearchOption.AllDirectories)
            .Select(RelativePath)
            .Order(StringComparer.Ordinal)
            .ToArray();
        var apiSource = string.Join(
            '\n',
            await Task.WhenAll(Directory.EnumerateFiles(
                    Path.Combine(RepositoryRoot, "src/Event.ControlPlane.API"),
                    "*.cs",
                    SearchOption.AllDirectories)
                .Where(path => !path.Contains(
                    $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}",
                    StringComparison.Ordinal))
                .Select(path => File.ReadAllTextAsync(path))));
        var program = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.API/Program.cs"));
        var hostEndpointExtensions = Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Blazor/Endpoints/ControlPlaneAuthEndpointExtensions.cs");

        await Assert.That(obsoleteModules).Count().IsEqualTo(17);
        await Assert.That(obsoleteMappings).Count().IsEqualTo(18);
        await Assert.That(obsoleteModules.Where(path => File.Exists(Path.Combine(RepositoryRoot, path))))
            .IsEmpty();
        await Assert.That(obsoleteMappings.Where(mapping => apiSource.Contains(mapping, StringComparison.Ordinal)))
            .IsEmpty();
        await Assert.That(inventory).IsEmpty();
        await Assert.That(File.Exists(hostEndpointExtensions)).IsTrue();
        await Assert.That(program).Contains("app.MapControllers()");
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
