// ABOUTME: Enforces private Control Plane project references and source boundaries.
// ABOUTME: Locks Phase 2 skeleton shape without introducing a reflection or architecture-test dependency.

using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Event.ControlPlane.Architecture.Tests;

public sealed class ControlPlaneArchitectureTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    [Test]
    public async Task HistoricalDedicatedPreviewMigration_IsCorrectedWithoutEditingHistory()
    {
        var historicalMigration = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Persistence/Migrations/20260712210818_BindDedicatedOnboardingExecution.cs"));
        var generator = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Persistence/Migrations/ControlPlaneMigrationsSqlGenerator.cs"));
        var registration = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Persistence/PersistenceServicesRegistration.cs"));

        await Assert.That(historicalMigration)
            .Contains("ck_client_onboarding_dedicated_previews_contract");
        await Assert.That(historicalMigration)
            .DoesNotContain("deployment_revision = table.Column<long>");
        await Assert.That(generator).Contains("client_onboarding_dedicated_previews");
        await Assert.That(generator).Contains("deployment_revision");
        await Assert.That(generator).Contains("ck_client_onboarding_dedicated_previews_contract");
        await Assert.That(registration)
            .Contains("ReplaceService<IMigrationsSqlGenerator, ControlPlaneMigrationsSqlGenerator>");
    }

    [Test]
    public async Task LegacyCallbackEngine_IsAbsentAfterAtomicSvixCutover()
    {
        string[] deletedFiles =
        [
            "src/Event.ControlPlane.Domain/Onboarding/ClientOnboardingCallbacks.cs",
            "src/Event.ControlPlane.Application/Features/Onboarding/ClientOnboardingCallbackPorts.cs",
            "src/Event.ControlPlane.Application/Features/Onboarding/ClientOnboardingCallbackEnqueuer.cs",
            "src/Event.ControlPlane.Application/Features/Onboarding/ClientOnboardingCallbackFeature.cs",
            "src/Event.ControlPlane.Application/Features/Onboarding/ClientOnboardingCallbackDeliveryProcessor.cs",
            "src/Event.ControlPlane.Application/Features/Onboarding/ClientOnboardingCallbackContracts.cs",
            "src/Event.ControlPlane.API/Onboarding/ClientOnboardingCallbackWorker.cs",
            "src/Event.ControlPlane.Infrastructure/Callbacks/ClientOnboardingCallbackSender.cs"
        ];

        await Assert.That(deletedFiles.Where(path => File.Exists(Path.Combine(RepositoryRoot, path))))
            .IsEmpty();

        string source = string.Join('\n', Directory.EnumerateFiles(
                Path.Combine(RepositoryRoot, "src"),
                "*.cs",
                SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(File.ReadAllText));
        string generatedClient = File.ReadAllText(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Blazor/Clients/ControlPlaneApiClient.g.cs"));

        await Assert.That(source).DoesNotContain("CallbackSubscriptionId");
        await Assert.That(source).DoesNotContain("CallbackSubscription");
        await Assert.That(source).DoesNotContain("ClientOnboardingCallbackDelivery");
        await Assert.That(source).DoesNotContain("IClientOnboardingCallbackSender");
        await Assert.That(source).DoesNotContain("CallbackDeliveryWorker");
        await Assert.That(source).DoesNotContain("SigningSecretReference");
        await Assert.That(source).Contains("ControlPlaneWebhookPublicationEnqueuer");
        await Assert.That(source).Contains("OutboundWebhookPublicationWorker");
        await Assert.That(generatedClient).DoesNotContain("CallbackDelivery");
        await Assert.That(generatedClient).DoesNotContain("CallbackSubscription");
    }

    [Test]
    public async Task ProductionProjectReferences_MatchPhaseTwoMatrix()
    {
        var expected = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["Event.ControlPlane.Domain"] = [],
            ["Event.ControlPlane.Application"] = ["Event.ControlPlane.Domain"],
            ["Event.ControlPlane.Persistence"] =
                ["Event.ControlPlane.Application", "Event.ControlPlane.Domain"],
            ["Event.ControlPlane.Infrastructure"] =
                ["Event.ControlPlane.Application", "Event.ControlPlane.Domain"],
            ["Event.ControlPlane.ServiceDefaults"] = [],
            ["Event.ControlPlane.API"] =
                [
                    "Event.ControlPlane.Application",
                    "Event.ControlPlane.Persistence",
                    "Event.ControlPlane.Infrastructure",
                    "Event.ControlPlane.ServiceDefaults"
                ],
            ["Event.ControlPlane.Blazor"] =
                ["Event.ControlPlane.Client", "Event.ControlPlane.ServiceDefaults"],
            ["Event.ControlPlane.Client"] = [],
            ["Event.ControlPlane.Maintenance"] =
                ["Event.ControlPlane.Application", "Event.ControlPlane.Persistence"],
            ["Event.ControlPlane.MigrationService"] =
                [
                    "Event.ControlPlane.Application",
                    "Event.ControlPlane.Infrastructure",
                    "Event.ControlPlane.Persistence",
                    "Event.ControlPlane.ServiceDefaults"
                ],
            ["Event.ControlPlane.AppHost"] =
                [
                    "Event.ControlPlane.API",
                    "Event.ControlPlane.Blazor",
                    "Event.ControlPlane.MigrationService"
                ]
        };

        var projects = ProductionProjects();
        await Assert.That(projects.Keys.Order(StringComparer.Ordinal))
            .IsEquivalentTo(expected.Keys.Order(StringComparer.Ordinal));

        foreach (var (projectName, references) in projects)
        {
            await Assert.That(references.Order(StringComparer.Ordinal))
                .IsEquivalentTo(expected[projectName].Order(StringComparer.Ordinal));
        }
    }

    [Test]
    public async Task LastOwnerRecovery_IsAvailableOnlyToTheMaintenanceExecutable()
    {
        foreach (var relativeDirectory in new[]
                 {
                     "src/Event.ControlPlane.API",
                     "src/Event.ControlPlane.Blazor"
                 })
        {
            foreach (var file in Directory.EnumerateFiles(
                         Path.Combine(RepositoryRoot, relativeDirectory),
                         "*.cs",
                         SearchOption.AllDirectories))
            {
                var source = await File.ReadAllTextAsync(file);
                await Assert.That(source).DoesNotContain("LastOwnerRecoveryService");
                await Assert.That(source).DoesNotContain("RecoverLastOwnerRequest");
            }
        }

        var maintenanceProgram = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Maintenance/Program.cs"));
        await Assert.That(maintenanceProgram).Contains("LastOwnerRecoveryService");
        await Assert.That(maintenanceProgram).Contains("TryAcquireRecoveryLeaseAsync");
    }

    [Test]
    public async Task OutboundWebhookPublicationMigration_StoresCanonicalBytesWithoutTransportSecrets()
    {
        var migrationDirectory = Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Persistence/Migrations");
        var migrations = Directory.GetFiles(
                migrationDirectory,
                "*PersistOutboundWebhookPublications.cs")
            .Where(path => !path.EndsWith(".Designer.cs", StringComparison.Ordinal))
            .ToArray();
        await Assert.That(migrations).Count().IsEqualTo(1);

        var source = await File.ReadAllTextAsync(migrations[0]);
        await Assert.That(source).Contains("outbound_webhook_publications");
        await Assert.That(source).Contains("partner_webhook_applications");
        await Assert.That(source).Contains("canonical_payload");
        await Assert.That(source).Contains("sha256(canonical_payload)");
        await Assert.That(source).Contains("ux_outbound_webhook_publications_owner_idempotency");
        await Assert.That(source).Contains("ix_outbound_webhook_publications_due");
        await Assert.That(source).Contains("ix_outbound_webhook_publications_reconcile");
        foreach (var forbiddenColumn in new[]
                 {
                     "endpoint_url",
                     "signing_secret",
                     "api_key",
                     "provider_response_body"
                 })
        {
            await Assert.That(source).DoesNotContain(forbiddenColumn);
        }
    }

    [Test]
    public async Task CallbackCutoverMigration_PreservesBoundedEvidenceAndDropsLegacyAuthority()
    {
        var migration = Directory.GetFiles(
                Path.Combine(RepositoryRoot, "src/Event.ControlPlane.Persistence/Migrations"),
                "*CutOverToSvixPublications.cs")
            .Single(path => !path.EndsWith(".Designer.cs", StringComparison.Ordinal));
        var source = await File.ReadAllTextAsync(migration);
        var upSource = source[..source.IndexOf("protected override void Down", StringComparison.Ordinal)];

        await Assert.That(upSource).Contains("webhook.legacy-cutover");
        await Assert.That(upSource).Contains("legacy_callback_cutover_ambiguous");
        await Assert.That(upSource).Contains("client_onboarding_callback_deliveries");
        await Assert.That(upSource).Contains("callback_subscriptions");
        await Assert.That(upSource).Contains("callback_subscription_id");
        await Assert.That(upSource).Contains("canonical_payload");
        await Assert.That(upSource).Contains("sha256(canonical.canonical_payload)");
        await Assert.That(upSource).DoesNotContain("signing_secret_reference,");
        await Assert.That(upSource).DoesNotContain("endpoint,");
        await Assert.That(upSource).DoesNotContain("last_signing_key_id,");
        await Assert.That(upSource).DoesNotContain("last_signing_key_version,");
    }

    [Test]
    public async Task CanonicalWebhookEnqueuer_IsProviderFreeAndIsTheSoleRuntimeEnqueuePath()
    {
        var source = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Application/Webhooks/ControlPlaneWebhookPublicationEnqueuer.cs"));
        await Assert.That(source).Contains("SerializeToUtf8Bytes");
        await Assert.That(source).Contains("SHA256.HashData");
        await Assert.That(source).Contains("GetByIdempotencyKeyAsync");
        await Assert.That(source).Contains("publications.AddAsync");
        await Assert.That(source).DoesNotContain("ClientOnboardingCallbackEnqueuer");
        await Assert.That(source).DoesNotContain("IClientOnboardingCallbackSender");
        await Assert.That(source).DoesNotContain("Svix");

        var onboardingFeature = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Application/Features/Onboarding/ClientOnboardingFeature.cs"));
        var operationProcessor = string.Join('\n', await Task.WhenAll(Directory.GetFiles(
            Path.Combine(RepositoryRoot, "src/Event.ControlPlane.Application/Features/Operations"),
            "ProvisioningOperationProcessor*.cs",
            SearchOption.TopDirectoryOnly)
            .Select(path => File.ReadAllTextAsync(path))));
        await Assert.That(onboardingFeature).Contains("ControlPlaneWebhookPublicationEnqueuer");
        await Assert.That(operationProcessor).Contains("ControlPlaneWebhookPublicationEnqueuer");
        await Assert.That(onboardingFeature).DoesNotContain("ClientOnboardingCallbackEnqueuer");
        await Assert.That(operationProcessor).DoesNotContain("ClientOnboardingCallbackEnqueuer");
    }

    [Test]
    public async Task ProductionProjects_DoNotReferencePublicEventRepositoryProjects()
    {
        foreach (var projectPath in Directory.EnumerateFiles(
            Path.Combine(RepositoryRoot, "src"),
            "*.csproj",
            SearchOption.AllDirectories))
        {
            var projectDirectory = Path.GetDirectoryName(projectPath)!;
            foreach (var include in ProjectReferenceIncludes(projectPath))
            {
                var fullPath = Path.GetFullPath(Path.Combine(projectDirectory, include));
                var referencedProjectName = Path.GetFileNameWithoutExtension(fullPath);

                await Assert.That(fullPath.StartsWith(RepositoryRoot, StringComparison.Ordinal))
                    .IsTrue();
                await Assert.That(referencedProjectName.StartsWith("Explore.", StringComparison.Ordinal))
                    .IsFalse();
                await Assert.That(referencedProjectName)
                    .IsNotEqualTo("Event.Web.BffHosting")
                    .And
                    .IsNotEqualTo("Explore.Secrets")
                    .And
                    .IsNotEqualTo("Explore.ServiceDefaults");
            }
        }
    }

    [Test]
    public async Task ProductionSources_ContainNoPublicEventNamespaces()
    {
        string[] forbidden =
        [
            "Explore.",
            "Event.Web.BffHosting",
            "Explore.Secrets",
            "Explore.ServiceDefaults"
        ];

        foreach (var file in ProductionSourceFiles())
        {
            var source = await File.ReadAllTextAsync(file);
            foreach (var text in forbidden)
            {
                await Assert.That(source).DoesNotContain(text);
            }
        }
    }

    [Test]
    public async Task ProductionCSharpSources_UseControlPlaneNamespace()
    {
        var violations = new List<string>();

        foreach (var file in ProductionCSharpSourceFiles())
        {
            var source = await File.ReadAllTextAsync(file);
            foreach (var namespaceName in DeclaredNamespaces(source))
            {
                if (!namespaceName.StartsWith("Event.ControlPlane.", StringComparison.Ordinal)
                    && !namespaceName.Equals("Event.ControlPlane", StringComparison.Ordinal))
                {
                    violations.Add($"{RelativePath(file)} declares {namespaceName}");
                }
            }
        }

        await Assert.That(string.Join(Environment.NewLine, violations)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task CqrsSources_LiveInApplicationProject()
    {
        var violations = new List<string>();

        foreach (var file in ProductionCSharpSourceFiles())
        {
            var source = StripCSharpCommentsAndStrings(await File.ReadAllTextAsync(file));
            if (!ContainsCqrsMarker(source))
            {
                continue;
            }

            if (!IsApplicationSourceFile(file))
            {
                violations.Add(RelativePath(file));
            }
        }

        await Assert.That(string.Join(Environment.NewLine, violations)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Client_RemainsRazorClassLibraryWithoutWasmHostOrInteractiveAuto()
    {
        var clientProjectPath = Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Client/Event.ControlPlane.Client.csproj");
        var project = await File.ReadAllTextAsync(clientProjectPath);

        await Assert.That(project).Contains("<Project Sdk=\"Microsoft.NET.Sdk.Razor\">");
        await Assert.That(project).DoesNotContain("Microsoft.NET.Sdk.BlazorWebAssembly");
        await Assert.That(project).DoesNotContain("Microsoft.AspNetCore.Components.WebAssembly");
        await Assert.That(project).DoesNotContain("ProjectReference");

        foreach (var file in Directory.EnumerateFiles(
            Path.Combine(RepositoryRoot, "src/Event.ControlPlane.Client"),
            "*",
            SearchOption.AllDirectories).Where(IsTextSourceFile))
        {
            await Assert.That(await File.ReadAllTextAsync(file)).DoesNotContain("InteractiveAuto");
        }
    }

    [Test]
    public async Task BlazorHost_UsesInteractiveServerAndClientAdditionalAssembly()
    {
        var program = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Blazor/Program.cs"));
        var app = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Blazor/Components/App.razor"));

        await Assert.That(program).Contains(".AddInteractiveServerComponents()");
        await Assert.That(program).Contains(".AddInteractiveServerRenderMode()");
        await Assert.That(program).Contains(".AddAdditionalAssemblies(ControlPlaneClientAssembly.Value)");
        await Assert.That(program).DoesNotContain("InteractiveAuto");
        await Assert.That(app).Contains("@rendermode=\"InteractiveServer\"");
        await Assert.That(app).DoesNotContain("InteractiveAuto");
    }

    [Test]
    public async Task HumanOperatorPolicy_RequiresScopeAndAssignedRealmRole()
    {
        var authentication = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.API/Authentication/ControlPlaneJwtAuthenticationExtensions.cs"));

        await Assert.That(authentication).Contains("HasScope(context.User, HumanOperatorScope)");
        await Assert.That(authentication).Contains("policy.RequireRole(HumanOperatorRole)");
        await Assert.That(authentication).Contains("HumanOperatorRole = \"control-plane-operator\"");
    }

    [Test]
    public async Task EventRuntimeMode_IsNotDerivedFromInfrastructurePlacement()
    {
        var manifestBuilder = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Infrastructure/Provisioning/EventStackManifestBuilder.cs"));
        var specification = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Domain/Deployments/EventDeploymentSpecification.cs"));

        await Assert.That(manifestBuilder)
            .Contains("Plain(\"DEPLOYMENT_MODE\", specification.EventDeploymentMode.ToString())");
        await Assert.That(manifestBuilder).DoesNotContain("DeploymentMode(specification.InfrastructurePlacement)");
        await Assert.That(specification).Contains("EventDeploymentMode EventDeploymentMode");
        await Assert.That(specification).Contains("InfrastructurePlacement InfrastructurePlacement");
        await Assert.That(specification).DoesNotContain("EventDeploymentTopology");
    }

    [Test]
    public async Task TenantOnboardingExecution_UsesOnlyEventManagementReferences()
    {
        var source = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Application/Features/Operations/ProvisioningOperationProcessor.TenantOnboarding.cs"));

        await Assert.That(source).Contains("eventManagementClient");
        await Assert.That(source).Contains("ProvisionTenantAsync");
        await Assert.That(source).Contains("GetTenantProvisioningOperationAsync");
        await Assert.That(source).DoesNotContain("ICoolifyClient");
        await Assert.That(source).DoesNotContain("coolifyClient");
        await Assert.That(source).DoesNotContain("DbContext");
        await Assert.That(source).DoesNotContain("TenantRepository");
        await Assert.That(source).DoesNotContain("Explore.");
    }

    [Test]
    public async Task DedicatedOnboardingProjections_ExcludeBootstrapSecrets()
    {
        var projectionFiles = new[]
        {
            "src/Event.ControlPlane.Domain/Onboarding/ClientOnboardingDedicatedPreview.cs",
            "src/Event.ControlPlane.Application/Features/Onboarding/ClientOnboardingContracts.cs",
            "src/Event.ControlPlane.API/Onboarding/ClientOnboardingEndpointExtensions.cs"
        };
        foreach (var relativePath in projectionFiles)
        {
            var source = await File.ReadAllTextAsync(Path.Combine(RepositoryRoot, relativePath));
            await Assert.That(source).DoesNotContain("RegistrationToken");
            await Assert.That(source).DoesNotContain("RegistrationSecretReference");
            await Assert.That(source).DoesNotContain("CredentialReference");
        }

        var coordinator = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Application/Features/Operations/ProvisioningOperationProcessor.Onboarding.cs"));
        var auditStart = coordinator.IndexOf("private Task AppendDedicatedAuditAsync", StringComparison.Ordinal);
        var auditEnd = coordinator.IndexOf("private static CommandResult", auditStart, StringComparison.Ordinal);
        var auditProjection = coordinator[auditStart..auditEnd];
        await Assert.That(auditProjection).DoesNotContain("RegistrationToken");
        await Assert.That(auditProjection).DoesNotContain("registrationBootstrapSecrets");
        await Assert.That(auditProjection).DoesNotContain("CredentialReference");
    }

    [Test]
    public async Task Dockerfile_UsesOnlyPrivateRepositoryProjectPaths()
    {
        var dockerfile = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Blazor/Dockerfile"));
        string[] privateProjectPaths =
        [
            "src/Event.ControlPlane.Blazor/Event.ControlPlane.Blazor.csproj",
            "src/Event.ControlPlane.Client/Event.ControlPlane.Client.csproj",
            "src/Event.ControlPlane.ServiceDefaults/Event.ControlPlane.ServiceDefaults.csproj"
        ];

        foreach (var path in privateProjectPaths)
        {
            await Assert.That(dockerfile).Contains(path);
            await Assert.That(File.Exists(Path.Combine(RepositoryRoot, path))).IsTrue();
        }

        await Assert.That(dockerfile).DoesNotContain("/home/amir/ISLAMU/Github/Event");
        await Assert.That(dockerfile).DoesNotContain("Explore.");
        await Assert.That(dockerfile).DoesNotContain("Event.Web.BffHosting");
    }

    private static Dictionary<string, string[]> ProductionProjects() =>
        Directory.EnumerateFiles(Path.Combine(RepositoryRoot, "src"), "*.csproj", SearchOption.AllDirectories)
            .ToDictionary(
                ProjectNameFromPath,
                path => ProjectReferenceIncludes(path)
                    .Select(include => ProjectNameFromPath(include.Replace('\\', '/')))
                    .Order(StringComparer.Ordinal)
                    .ToArray(),
                StringComparer.Ordinal);

    private static IEnumerable<string> ProjectReferenceIncludes(string projectPath) =>
        XDocument.Load(projectPath)
            .Descendants("ProjectReference")
            .Select(element => element.Attribute("Include")?.Value)
            .OfType<string>();

    private static IEnumerable<string> ProductionSourceFiles() =>
        Directory.EnumerateFiles(Path.Combine(RepositoryRoot, "src"), "*", SearchOption.AllDirectories)
            .Where(IsTextSourceFile)
            .Where(path => !path.EndsWith("EventApiClient.g.cs", StringComparison.Ordinal));

    private static IEnumerable<string> ProductionCSharpSourceFiles() =>
        Directory.EnumerateFiles(Path.Combine(RepositoryRoot, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !IsGeneratedCSharpSourceFile(path))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    private static IEnumerable<string> DeclaredNamespaces(string source) =>
        NamespaceDeclarationPattern().Matches(source)
            .Select(match => match.Groups[1].Value);

    private static bool ContainsCqrsMarker(string source) =>
        CqrsInterfacePattern().IsMatch(source)
        || CqrsTypeNamePattern().IsMatch(source);

    private static bool IsApplicationSourceFile(string path) =>
        path.StartsWith(
            Path.Combine(RepositoryRoot, "src/Event.ControlPlane.Application") + Path.DirectorySeparatorChar,
            StringComparison.Ordinal);

    private static bool IsGeneratedCSharpSourceFile(string path)
    {
        var fileName = Path.GetFileName(path);
        return fileName.EndsWith(".g.cs", StringComparison.Ordinal)
            || fileName.EndsWith(".generated.cs", StringComparison.Ordinal)
            || fileName.EndsWith(".Designer.cs", StringComparison.Ordinal);
    }

    private static string ProjectNameFromPath(string path) =>
        Path.GetFileNameWithoutExtension(path)
        ?? throw new InvalidOperationException($"Could not determine project name for {path}.");

    private static string RelativePath(string path) =>
        Path.GetRelativePath(RepositoryRoot, path).Replace('\\', '/');

    private static string StripCSharpCommentsAndStrings(string source)
    {
        var chars = source.ToCharArray();

        for (var index = 0; index < chars.Length; index++)
        {
            if (chars[index] == '/' && index + 1 < chars.Length && chars[index + 1] == '/')
            {
                while (index < chars.Length && chars[index] is not '\r' and not '\n')
                {
                    chars[index++] = ' ';
                }
            }
            else if (chars[index] == '/' && index + 1 < chars.Length && chars[index + 1] == '*')
            {
                chars[index++] = ' ';
                chars[index] = ' ';
                while (index + 1 < chars.Length && (chars[index] != '*' || chars[index + 1] != '/'))
                {
                    chars[index++] = ' ';
                }

                if (index + 1 < chars.Length)
                {
                    chars[index++] = ' ';
                    chars[index] = ' ';
                }
            }
            else if (chars[index] == '"' || chars[index] == '\'')
            {
                var quote = chars[index];
                chars[index++] = ' ';
                while (index < chars.Length)
                {
                    if (chars[index] == '\\' && quote == '"' && index + 1 < chars.Length)
                    {
                        chars[index++] = ' ';
                        chars[index] = ' ';
                    }
                    else if (chars[index] == quote)
                    {
                        chars[index] = ' ';
                        break;
                    }
                    else if (chars[index] is '\r' or '\n')
                    {
                        break;
                    }
                    else
                    {
                        chars[index] = ' ';
                    }

                    index++;
                }
            }
        }

        return new string(chars);
    }

    private static bool IsTextSourceFile(string path)
    {
        if (path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
            || path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
        {
            return false;
        }

        var extension = Path.GetExtension(path);
        return extension is ".cs" or ".razor" or ".csproj" or ".json"
            || Path.GetFileName(path) == "Dockerfile";
    }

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

    private static Regex NamespaceDeclarationPattern() =>
        new(@"^\s*namespace\s+([A-Za-z_][A-Za-z0-9_.]*)\s*[;{]", RegexOptions.Multiline | RegexOptions.CultureInvariant);

    private static Regex CqrsInterfacePattern() =>
        new(@"\bIRequestHandler\s*<", RegexOptions.CultureInvariant);

    private static Regex CqrsTypeNamePattern() =>
        new(
            @"\b(?:class|record(?:\s+(?:class|struct))?|struct|interface)\s+[A-Za-z_][A-Za-z0-9_]*(?:Command|Query|CommandHandler|QueryHandler|CommandValidator|QueryValidator)\b",
            RegexOptions.CultureInvariant);
}
