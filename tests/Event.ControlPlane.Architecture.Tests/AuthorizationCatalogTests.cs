// ABOUTME: Verifies the closed authorization catalog, anti-corruption boundary, and fact mapping seams.
// ABOUTME: Fails when requests, relations, policy actions, or context contributors drift or bypass the closed boundary.

using System.Reflection;
using System.Text.RegularExpressions;
using Event.ControlPlane.API.Initialization;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.ManagedInstances;
using Event.ControlPlane.API.Onboarding;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Webhooks;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Event.ControlPlane.Architecture.Tests;

public sealed class AuthorizationCatalogTests
{
    [Test]
    public async Task SecretBearingEndpoints_UseOneNoStorePolicy()
    {
        MethodInfo[] endpoints =
        [
            typeof(ControlPlaneInitializationController).GetMethod(
                nameof(ControlPlaneInitializationController.IssueProof))!,
            typeof(ManagedEventInstanceController).GetMethod(
                nameof(ManagedEventInstanceController.IssueRegistrationChallenge))!,
            typeof(WebhookPortalController).GetMethod(
                nameof(WebhookPortalController.CreatePortalAccess))!
        ];

        foreach (MethodInfo endpoint in endpoints)
        {
            ResponseCacheAttribute[] policies = endpoint
                .GetCustomAttributes<ResponseCacheAttribute>()
                .ToArray();
            await Assert.That(policies).HasSingleItem();
            await Assert.That(policies[0].NoStore).IsTrue();
            await Assert.That(policies[0].Location).IsEqualTo(ResponseCacheLocation.None);
        }
    }

    [Test]
    public async Task WebhookManagement_UsesOnlyProtectedShortLivedSvixPortalAccess()
    {
        string root = FindRepositoryRoot();
        string controller = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src/Event.ControlPlane.API/Onboarding/WebhookPortalController.cs"));
        string portal = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src/Event.ControlPlane.Application/Webhooks/PartnerWebhookPortalFeature.cs"));
        string publisher = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src/Event.ControlPlane.Infrastructure/Webhooks/SvixMessagePublisher.cs"));

        await Assert.That(controller).Contains("[Route(\"api/webhooks\")]");
        await Assert.That(controller).Contains("[HttpPost(\"portal-access\"");
        await Assert.That(controller).Contains("[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]");
        await Assert.That(controller).DoesNotContain("/api/callback-subscriptions");
        await Assert.That(controller).DoesNotContain("CreateCallbackSubscriptionRequest");
        await Assert.That(controller).DoesNotContain("SigningSecret");
        await Assert.That(portal).Contains("TimeSpan.FromMinutes(15)");
        await Assert.That(portal).Contains("ManageEndpointSecret");
        await Assert.That(publisher).Contains("app-portal-access");
        await Assert.That(publisher).Contains("EnsureApplicationAsync");
    }

    [Test]
    public async Task SvixInfrastructure_HasOneProtectedBoundedPublisherRegistration()
    {
        string root = FindRepositoryRoot();
        string registration = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src/Event.ControlPlane.Infrastructure/InfrastructureServicesRegistration.cs"));
        string publisher = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src/Event.ControlPlane.Infrastructure/Webhooks/SvixMessagePublisher.cs"));
        string credentialStore = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src/Event.ControlPlane.Infrastructure/Webhooks/ProtectedSvixAuthTokenStore.cs"));
        string[] alternatePublishers = Directory
            .GetFiles(
                Path.Combine(root, "src/Event.ControlPlane.Infrastructure"),
                "*Svix*Publisher*.cs",
                SearchOption.AllDirectories)
            .Where(path => !path.EndsWith("SvixMessagePublisher.cs", StringComparison.Ordinal))
            .ToArray();

        await Assert.That(Regex.Matches(
            registration,
            "AddSingleton<ISvixMessagePublisher, SvixMessagePublisher>").Count).IsEqualTo(1);
        await Assert.That(registration).Contains("ProtectedSvixAuthTokenStore");
        await Assert.That(registration).Contains("AllowAutoRedirect = false");
        await Assert.That(registration).Contains("UseCookies = false");
        await Assert.That(publisher).Contains("transformationsParams");
        await Assert.That(publisher).Contains("rawPayload");
        await Assert.That(publisher).Contains("Idempotency-Key");
        await Assert.That(publisher).Contains("payloadRetentionPeriod");
        await Assert.That(publisher).DoesNotContain("ReadAsStringAsync");
        await Assert.That(credentialStore).Contains("CreateProtector(\"Credentials\", \"SvixAuth\", \"v1\")");
        await Assert.That(alternatePublishers).IsEmpty();
    }

    [Test]
    public async Task SvixBoundary_HasOneProviderNamedPortAndNoTransportLeakage()
    {
        Type[] publisherContracts = typeof(ControlPlaneWebhookEventCatalog).Assembly
            .GetTypes()
            .Where(type => type.IsInterface
                && type.Namespace == typeof(ControlPlaneWebhookEventCatalog).Namespace
                && type.Name.Contains("Svix", StringComparison.Ordinal))
            .ToArray();
        var sourcePath = Path.Combine(
            FindRepositoryRoot(),
            "src/Event.ControlPlane.Application/Webhooks/ISvixMessagePublisher.cs");
        var source = File.Exists(sourcePath)
            ? await File.ReadAllTextAsync(sourcePath)
            : string.Empty;

        await Assert.That(publisherContracts.Length).IsEqualTo(1);
        await Assert.That(publisherContracts[0].Name).IsEqualTo("ISvixMessagePublisher");
        await Assert.That(source).Contains("ReadOnlyMemory<byte>");
        await Assert.That(source).DoesNotContain("HttpClient");
        await Assert.That(source).DoesNotContain("HttpRequest");
        await Assert.That(source).DoesNotContain("Svix.Sdk");
        await Assert.That(source).DoesNotContain("PublisherFactory");
        await Assert.That(source).DoesNotContain("ProviderSelector");
    }

    [Test]
    public async Task SvixReconciliationDocumentation_IsSourceBackedBoundedAndSameIdentity()
    {
        var path = Path.Combine(FindRepositoryRoot(), "docs/SVIX_RECONCILIATION.md");
        var source = File.Exists(path) ? await File.ReadAllTextAsync(path) : string.Empty;

        await Assert.That(source).Contains("Idempotency-Key");
        await Assert.That(source).Contains("eventId");
        await Assert.That(source).Contains("GetAsync");
        await Assert.That(source).Contains("12 hours");
        await Assert.That(source).Contains("identical request");
        await Assert.That(source).Contains("dead-letter");
        await Assert.That(source).Contains("operator action");
        await Assert.That(source).Contains("docs.svix.com/idempotency");
        await Assert.That(source).Contains("csharp/Svix/Message.cs");
        await Assert.That(source).DoesNotContain("indefinite lookup guarantee");
        await Assert.That(source).DoesNotContain("new event identity");
    }

    [Test]
    public async Task EveryConcreteMediatRRequest_IsExplicitlyClassifiedExactlyOnce()
    {
        Type[] applicationRequests = typeof(IAuthorizedRequest).Assembly
            .GetTypes()
            .Where(type => !type.IsAbstract && typeof(IBaseRequest).IsAssignableFrom(type))
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .ToArray();
        Type[] catalogRequests = ControlPlaneAuthorizationCatalog.Entries
            .Where(entry => entry.RequestType is not null)
            .Select(entry => entry.RequestType!)
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .ToArray();
        Type[] unrestrictedRequests = ControlPlaneAuthorizationCatalog.UnrestrictedRequestTypes
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .ToArray();

        await Assert.That(catalogRequests.Intersect(unrestrictedRequests)).IsEmpty();
        await Assert.That(catalogRequests.Concat(unrestrictedRequests))
            .IsEquivalentTo(applicationRequests);
        await Assert.That(catalogRequests.Distinct().Count()).IsEqualTo(catalogRequests.Length);
        await Assert.That(unrestrictedRequests.Distinct().Count())
            .IsEqualTo(unrestrictedRequests.Length);
        await Assert.That(ControlPlaneAuthorizationCatalog.Entries.Count(entry =>
                entry.RequestType == typeof(CompleteManagedInstanceRegistrationCommand)))
            .IsEqualTo(1);
    }

    [Test]
    public async Task MutationRelations_AppearInCatalogAndRuntimeRegistry()
    {
        string[] catalogRelations = ControlPlaneAuthorizationCatalog.Entries
            .Where(entry => entry.MutationRelation is not null)
            .Select(entry => entry.MutationRelation!)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        string[] runtimeRelations = ControlPlaneMutationRelations.RegisteredRelations
            .Order(StringComparer.Ordinal)
            .ToArray();

        await Assert.That(catalogRelations).IsEquivalentTo(runtimeRelations);
        await Assert.That(ControlPlaneAuthorizationCatalog.Entries
                .Where(entry => entry.MutationRelation is not null)
                .All(entry => !string.IsNullOrWhiteSpace(entry.Action)
                    && !string.IsNullOrWhiteSpace(entry.ResourceKind)))
            .IsTrue();
    }

    [Test]
    public async Task Catalog_IsProviderNeutralAndExceptionsAreExplicit()
    {
        ControlPlaneAuthorizationCatalog.Validate();

        await Assert.That(ControlPlaneAuthorizationCatalog.Entries.Any(entry =>
                entry.Classification == ControlPlaneAuthorizationClassification.BootstrapHuman))
            .IsTrue();
        await Assert.That(ControlPlaneAuthorizationCatalog.Entries.Any(entry =>
                entry.Classification == ControlPlaneAuthorizationClassification.PartnerMachine))
            .IsTrue();
        await Assert.That(ControlPlaneAuthorizationCatalog.Entries.Any(entry =>
                entry.Classification == ControlPlaneAuthorizationClassification.RegistrationChallenge))
            .IsTrue();
        await Assert.That(ControlPlaneAuthorizationCatalog.UnrestrictedRequestTypes).IsEmpty();
        await Assert.That(typeof(ControlPlaneAuthorizationCatalog).Assembly.GetReferencedAssemblies()
                .Any(reference => reference.Name?.Contains("Cerbos", StringComparison.OrdinalIgnoreCase) == true))
            .IsFalse();
    }

    [Test]
    public async Task CerbosBoundary_HasOneClientAndNoProviderSelectionOrTransportLeakage()
    {
        Type[] clientContracts = typeof(ICerbosDecisionClient).Assembly
            .GetTypes()
            .Where(type => type.IsInterface
                && type.Namespace == typeof(ICerbosDecisionClient).Namespace
                && type.Name.Contains("Cerbos", StringComparison.Ordinal))
            .ToArray();
        var source = await File.ReadAllTextAsync(Path.Combine(
            FindRepositoryRoot(),
            "src/Event.ControlPlane.Application/Authorization/CerbosAuthorizationContracts.cs"));

        await Assert.That(clientContracts.Length).IsEqualTo(1);
        await Assert.That(clientContracts[0]).IsEqualTo(typeof(ICerbosDecisionClient));
        await Assert.That(source).DoesNotContain("ProviderSelector");
        await Assert.That(source).DoesNotContain("ProviderFactory");
        await Assert.That(source).DoesNotContain("HttpClient");
        await Assert.That(source).DoesNotContain("Grpc");
        await Assert.That(source).DoesNotContain("Google.Protobuf");
    }

    [Test]
    public async Task ResourceFactContributors_LoadFactsWithoutCallingOrDecidingCerbos()
    {
        var source = await File.ReadAllTextAsync(Path.Combine(
            FindRepositoryRoot(),
            "src/Event.ControlPlane.Application/Authorization/CerbosAuthorizationContext.cs"));

        await Assert.That(source).Contains("IAuthorizationResourceFactsContributor");
        await Assert.That(source).DoesNotContain("ICerbosDecisionClient");
        await Assert.That(source).DoesNotContain("CerbosDecisionOutcome");
        await Assert.That(source).DoesNotContain("CheckAsync");
        await Assert.That(source).DoesNotContain("CheckBatchAsync");
    }

    [Test]
    public async Task ResourceFactResolver_IsTypedOwnerScopedAndNeverReflective()
    {
        string source = await File.ReadAllTextAsync(Path.Combine(
            FindRepositoryRoot(),
            "src/Event.ControlPlane.Application/Authorization/AuthorizationResourceFactsResolver.cs"));

        await Assert.That(source).Contains("AuthorizationResourceFactsResolver");
        await Assert.That(source).Contains("CatalogAuthorizationResourceFactsContributor<TRequest>");
        await Assert.That(source).Contains("IPartnerAccountRepository");
        await Assert.That(source).Contains("ICustomerAccountRepository");
        await Assert.That(source).DoesNotContain("GetProperty(");
        await Assert.That(source).DoesNotContain("dynamic");
        await Assert.That(source).DoesNotContain("ICerbosDecisionClient");
        await Assert.That(source).DoesNotContain("CerbosDecisionOutcome");
    }

    [Test]
    public async Task AuthorizationPipeline_UsesOneCentralCerbosBoundaryWithoutPerRequestRegistrations()
    {
        string root = FindRepositoryRoot();
        var behavior = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src/Event.ControlPlane.Application/Behaviors/AuthorizationBehavior.cs"));
        var registrations = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src/Event.ControlPlane.Application/ApplicationServicesRegistration.cs"));

        await Assert.That(behavior).Contains("ICerbosDecisionClient");
        await Assert.That(behavior).Contains("ControlPlaneAuthorizationCatalog");
        await Assert.That(behavior).Contains("CerbosAuthorizationContextMapper");
        await Assert.That(behavior).DoesNotContain("IRequestAuthorizer");
        await Assert.That(Count(behavior, ".CheckAsync(")).IsEqualTo(1);
        await Assert.That(registrations).DoesNotContain("IRequestAuthorizer<");
    }

    [Test]
    public async Task LocalDecisionEngine_IsAbsentWhileTypedFactsAndMarkersRemain()
    {
        string root = FindRepositoryRoot();
        string authorizationRoot = Path.Combine(
            root,
            "src/Event.ControlPlane.Application/Authorization");
        string applicationSource = string.Join(
            Environment.NewLine,
            Directory.GetFiles(
                    Path.Combine(root, "src/Event.ControlPlane.Application"),
                    "*.cs",
                    SearchOption.AllDirectories)
                .Select(File.ReadAllText));
        string contracts = await File.ReadAllTextAsync(Path.Combine(
            authorizationRoot,
            "AuthorizationContracts.cs"));
        string partnerContracts = await File.ReadAllTextAsync(Path.Combine(
            authorizationRoot,
            "PartnerMachineAuthorizationContracts.cs"));

        await Assert.That(File.Exists(Path.Combine(
                authorizationRoot,
                "HumanOperatorRequestAuthorizer.cs")))
            .IsFalse();
        await Assert.That(File.Exists(Path.Combine(
                authorizationRoot,
                "PartnerMachineRequestAuthorizer.cs")))
            .IsFalse();
        await Assert.That(applicationSource).DoesNotContain("IRequestAuthorizer");
        await Assert.That(applicationSource).DoesNotContain("AuthorizationDecision");
        await Assert.That(applicationSource).DoesNotContain("PartnerMachineAuthorization.HasPermission");
        await Assert.That(applicationSource).DoesNotContain("control-plane-operator");
        await Assert.That(applicationSource).DoesNotContain("realm_access");
        await Assert.That(applicationSource).DoesNotContain("resource_access");
        await Assert.That(contracts).Contains("public interface IAuthorizedRequest;");
        await Assert.That(contracts).Contains("RequestAuthorizationException");
        await Assert.That(partnerContracts).Contains("PartnerMachinePermission");
        await Assert.That(partnerContracts).Contains("PartnerMachineScopes");
        await Assert.That(partnerContracts).Contains("IPartnerMachineAuthorizedRequest");
    }

    [Test]
    public async Task Infrastructure_HasExactlyOneSdkBackedCerbosRuntimeRegistration()
    {
        string root = FindRepositoryRoot();
        var client = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src/Event.ControlPlane.Infrastructure/Authorization/CerbosDecisionClient.cs"));
        var registrations = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src/Event.ControlPlane.Infrastructure/InfrastructureServicesRegistration.cs"));
        var project = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src/Event.ControlPlane.Infrastructure/Event.ControlPlane.Infrastructure.csproj"));

        await Assert.That(client).Contains("Cerbos.Sdk");
        await Assert.That(client).Contains(": ICerbosDecisionClient");
        await Assert.That(project).Contains("PackageReference Include=\"Cerbos.Sdk\"");
        await Assert.That(Count(registrations, "AddSingleton<ICerbosDecisionClient, CerbosDecisionClient>")).IsEqualTo(1);
        await Assert.That(registrations).DoesNotContain("LocalCerbos");
        await Assert.That(registrations).DoesNotContain("NullCerbos");
        await Assert.That(registrations).DoesNotContain("DisabledCerbos");
    }

    [Test]
    public async Task MutationControllers_UseTheSingleGlobalBatchedHalAuthorizationFilter()
    {
        string apiRoot = Path.Combine(FindRepositoryRoot(), "src/Event.ControlPlane.API");
        string[] mutationControllerFiles = Directory.GetFiles(apiRoot, "*Controller.cs", SearchOption.AllDirectories)
            .Where(path => File.ReadAllText(path).Contains(
                "[ControlPlaneMutationRelationMetadata(",
                StringComparison.Ordinal))
            .ToArray();

        await Assert.That(mutationControllerFiles.Length).IsEqualTo(15);
        foreach (string path in mutationControllerFiles)
        {
            string source = await File.ReadAllTextAsync(path);
            await Assert.That(source).DoesNotContain("AddEndpointFilter<ControlPlaneHalAuthorizationFilter>()");
        }

        string platform = await File.ReadAllTextAsync(Path.Combine(
            apiRoot,
            "Platform/ControlPlaneApiPlatformExtensions.cs"));
        await Assert.That(Count(platform, "options.Filters.Add<ControlPlaneHalAuthorizationMvcFilter>()"))
            .IsEqualTo(1);
        await Assert.That(File.Exists(Path.Combine(
            apiRoot,
            "Infrastructure/CoolifyDiscoveryController.cs"))).IsTrue();
    }

    [Test]
    public async Task PrivatePolicies_CoverTheExactCatalogWithoutRuntimeEditor()
    {
        string root = FindRepositoryRoot();
        string policyRoot = Path.Combine(root, "policies/cerbos/resource_policies");
        string[] policyFiles = Directory.Exists(policyRoot)
            ? Directory.GetFiles(policyRoot, "*.yaml", SearchOption.TopDirectoryOnly)
            : [];
        var expected = ControlPlaneAuthorizationCatalog.Entries
            .GroupBy(entry => entry.ResourceKind, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.Select(entry => entry.Action).ToHashSet(StringComparer.Ordinal),
                StringComparer.Ordinal);
        var actual = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        foreach (string path in policyFiles)
        {
            string source = await File.ReadAllTextAsync(path);
            Match resourceMatch = Regex.Match(source, "(?m)^  resource: \\\"([^\\\"]+)\\\"$");
            string[] actions = Regex.Matches(source, "actions: \\[([^\\]]+)\\]")
                .SelectMany(match => Regex.Matches(match.Groups[1].Value, "\\\"([^\\\"]+)\\\"")
                    .Select(action => action.Groups[1].Value))
                .Distinct(StringComparer.Ordinal)
                .ToArray();

            await Assert.That(resourceMatch.Success).IsTrue();
            await Assert.That(actions).IsNotEmpty();
            await Assert.That(actual.TryAdd(
                    resourceMatch.Groups[1].Value,
                    actions.ToHashSet(StringComparer.Ordinal)))
                .IsTrue();
        }

        await Assert.That(actual.Keys).IsEquivalentTo(expected.Keys);
        foreach ((string resource, HashSet<string> actions) in expected)
        {
            await Assert.That(actual[resource]).IsEquivalentTo(actions);
        }

        string productionSource = string.Join('\n',
            Directory.GetFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
                .Select(File.ReadAllText));
        await Assert.That(productionSource).DoesNotContain("PolicyEditor");
        await Assert.That(productionSource).DoesNotContain("UpdateCerbosPolicy");
        await Assert.That(productionSource).DoesNotContain("CreateCerbosPolicy");
    }

    [Test]
    public async Task CerbosDocumentation_DefinesOneReproducibleFailClosedWorkflow()
    {
        string root = FindRepositoryRoot();
        var documents = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["readme"] = await File.ReadAllTextAsync(Path.Combine(root, "README.md")),
            ["security"] = await File.ReadAllTextAsync(Path.Combine(root, "docs/SECURITY.md")),
            ["api"] = await File.ReadAllTextAsync(Path.Combine(root, "docs/API.md")),
            ["operations"] = await File.ReadAllTextAsync(Path.Combine(root, "docs/OPERATIONS.md")),
            ["production"] = await File.ReadAllTextAsync(Path.Combine(root, "docs/PRODUCTION_OPERATIONS.md"))
        };
        string contributorPath = Path.Combine(root, "docs/CERBOS_POLICY_CONTRIBUTING.md");
        var violations = new List<string>();

        if (!File.Exists(contributorPath))
        {
            violations.Add("Cerbos policy contributor guide is missing");
        }
        else
        {
            documents["contributor"] = await File.ReadAllTextAsync(contributorPath);
        }

        Require(documents, violations, "readme", "docs/CERBOS_POLICY_CONTRIBUTING.md");
        Require(documents, violations, "security", "## Cerbos authorization boundary");
        Require(documents, violations, "api", "authorization_service_unavailable");
        Require(documents, violations, "operations", "expectedPolicyBundleVersion");
        Require(documents, violations, "production", "## Cerbos authorization troubleshooting");
        Require(documents, violations, "production", "Cerbos authorization");
        Require(documents, violations, "contributor", "## Ownership and review boundary");
        Require(documents, violations, "contributor", "## Reproducible contribution workflow");
        Require(documents, violations, "contributor", "scripts/check-cerbos-policies.sh");
        Require(documents, violations, "contributor", "BUNDLE_VERSION");
        Require(documents, violations, "contributor", "expectedPolicyBundleVersion");
        Require(documents, violations, "contributor", "loadedPolicyBundleVersion");
        Require(documents, violations, "contributor", "## Release activation and rollback");

        string[] prohibitedInstructions =
        [
            "enable local authorization",
            "fall back to Keycloak roles",
            "disable Cerbos checks",
            "serve cached allows"
        ];
        foreach ((string name, string content) in documents)
        {
            foreach (string prohibited in prohibitedInstructions)
            {
                if (content.Contains(prohibited, StringComparison.OrdinalIgnoreCase))
                {
                    violations.Add($"{name} suggests prohibited fallback: {prohibited}");
                }
            }
        }

        await Assert.That(string.Join(Environment.NewLine, violations)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task SvixDocumentation_DefinesOneProviderOwnedFailClosedWorkflow()
    {
        string root = FindRepositoryRoot();
        string runbookPath = Path.Combine(root, "docs/SVIX_WEBHOOK_OPERATIONS.md");
        var documents = new Dictionary<string, string>
        {
            ["readme"] = await File.ReadAllTextAsync(Path.Combine(root, "README.md")),
            ["security"] = await File.ReadAllTextAsync(Path.Combine(root, "docs/SECURITY.md")),
            ["partner"] = await File.ReadAllTextAsync(Path.Combine(root, "docs/PARTNER_AUTOMATION.md")),
            ["api"] = await File.ReadAllTextAsync(Path.Combine(root, "docs/API.md")),
            ["operations"] = await File.ReadAllTextAsync(Path.Combine(root, "docs/OPERATIONS.md")),
            ["production"] = await File.ReadAllTextAsync(Path.Combine(root, "docs/PRODUCTION_OPERATIONS.md")),
            ["events"] = await File.ReadAllTextAsync(Path.Combine(root, "docs/WEBHOOK_EVENTS.md")),
            ["reconciliation"] = await File.ReadAllTextAsync(Path.Combine(root, "docs/SVIX_RECONCILIATION.md"))
        };
        var violations = new List<string>();

        if (!File.Exists(runbookPath))
        {
            violations.Add("Svix webhook operations guide is missing");
        }
        else
        {
            documents["runbook"] = await File.ReadAllTextAsync(runbookPath);
        }

        Require(documents, violations, "readme", "docs/SVIX_WEBHOOK_OPERATIONS.md");
        Require(documents, violations, "security", "## Svix webhook boundary");
        Require(documents, violations, "partner", "/api/webhooks/portal-access");
        Require(documents, violations, "api", "Cache-Control: no-store");
        Require(documents, violations, "operations", "30 days");
        Require(documents, violations, "production", "Svix publication");
        Require(documents, violations, "events", "additive-only");
        Require(documents, violations, "reconciliation", "12 hours");
        Require(documents, violations, "runbook", "## Activation and rollback");
        Require(documents, violations, "runbook", "## API token rotation");
        Require(documents, violations, "runbook", "## Outage and recovery");
        Require(documents, violations, "runbook", "## Evidence-preserving cutover");
        Require(documents, violations, "runbook", "same event UUID");
        Require(documents, violations, "runbook", "no parallel delivery engine");

        string[] deletedGuidance =
        [
            "CallbackDeliveryWorker",
            "delivery-read resources remain",
            "Callback subscriptions are bound",
            "HMAC-SHA256 signed with schema",
            "custom callback sender"
        ];
        foreach ((string name, string content) in documents)
        {
            foreach (string deleted in deletedGuidance)
            {
                if (content.Contains(deleted, StringComparison.OrdinalIgnoreCase))
                {
                    violations.Add($"{name} documents deleted callback authority: {deleted}");
                }
            }
        }

        await Assert.That(string.Join(Environment.NewLine, violations)).IsEqualTo(string.Empty);
    }

    private static string FindRepositoryRoot()
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory, "Event.ControlPlane.slnx")))
            {
                return directory;
            }

            directory = Directory.GetParent(directory)?.FullName;
        }

        throw new InvalidOperationException("Repository root could not be located.");
    }

    private static int Count(string value, string fragment) =>
        value.Split(fragment, StringSplitOptions.None).Length - 1;

    private static void Require(
        IReadOnlyDictionary<string, string> documents,
        ICollection<string> violations,
        string document,
        string required)
    {
        if (!documents.TryGetValue(document, out string? content)
            || !content.Contains(required, StringComparison.Ordinal))
        {
            violations.Add($"{document} is missing: {required}");
        }
    }
}
