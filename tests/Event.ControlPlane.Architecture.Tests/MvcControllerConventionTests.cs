// ABOUTME: Enforces the Control Plane's non-URL MVC versioning and controller metadata conventions.
// ABOUTME: Uses isolated fixtures to keep business actions controller-owned and route identities unique.

using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Event.ControlPlane.Architecture.Tests;

public sealed partial class MvcControllerConventionTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();
    private static readonly string[] ExpectedBusinessControllers =
    [
        "src/Event.ControlPlane.API/Authentication/OperatorAuthorityController.cs",
        "src/Event.ControlPlane.API/Customers/CustomerController.cs",
        "src/Event.ControlPlane.API/Customers/CustomerProvisioningProfileController.cs",
        "src/Event.ControlPlane.API/Deployments/EventDeploymentController.cs",
        "src/Event.ControlPlane.API/Evidence/EvidenceController.cs",
        "src/Event.ControlPlane.API/Fleet/FleetController.cs",
        "src/Event.ControlPlane.API/Infrastructure/CoolifyConnectionController.cs",
        "src/Event.ControlPlane.API/Infrastructure/CoolifyDiscoveryController.cs",
        "src/Event.ControlPlane.API/Initialization/ControlPlaneInitializationController.cs",
        "src/Event.ControlPlane.API/ManagedInstances/ManagedEventInstanceController.cs",
        "src/Event.ControlPlane.API/ManagedInstances/ManagedInstanceRegistrationController.cs",
        "src/Event.ControlPlane.API/ManagedInstances/ProviderReconciliationController.cs",
        "src/Event.ControlPlane.API/Onboarding/ClientOnboardingController.cs",
        "src/Event.ControlPlane.API/Onboarding/ManagedTenantBindingController.cs",
        "src/Event.ControlPlane.API/Onboarding/PartnerCustomerController.cs",
        "src/Event.ControlPlane.API/Onboarding/WebhookPortalController.cs",
        "src/Event.ControlPlane.API/Operations/ProvisioningOperationController.cs",
        "src/Event.ControlPlane.API/Operators/OperatorAdministrationController.cs",
        "src/Event.ControlPlane.API/Partners/PartnerController.cs",
        "src/Event.ControlPlane.API/Support/SupportGrantController.cs",
        "src/Event.ControlPlane.API/Webhooks/OutboundWebhookPublicationController.cs"
    ];

    [Test]
    public async Task VersioningPackages_AreCentrallyPinnedAndReferencedOnlyByApi()
    {
        var packageCatalog = XDocument.Load(Path.Combine(RepositoryRoot, "Directory.Packages.props"));
        var versioningPackages = packageCatalog.Descendants("PackageVersion")
            .Select(element => new
            {
                Name = element.Attribute("Include")?.Value,
                Version = element.Attribute("Version")?.Value
            })
            .Where(package => package.Name?.StartsWith("Asp.Versioning.", StringComparison.Ordinal) is true)
            .ToArray();

        await Assert.That(versioningPackages.Select(package => $"{package.Name}:{package.Version}"))
            .IsEquivalentTo(new[]
            {
                "Asp.Versioning.Mvc:8.1.0",
                "Asp.Versioning.Mvc.ApiExplorer:8.1.0"
            });

        var apiProjectPath = Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.API/Event.ControlPlane.API.csproj");
        var apiProject = XDocument.Load(apiProjectPath);
        var apiReferences = apiProject.Descendants("PackageReference")
            .Where(element => element.Attribute("Include")?.Value
                ?.StartsWith("Asp.Versioning.", StringComparison.Ordinal) is true)
            .ToArray();
        await Assert.That(apiReferences.Select(element => element.Attribute("Include")!.Value))
            .IsEquivalentTo(new[] { "Asp.Versioning.Mvc", "Asp.Versioning.Mvc.ApiExplorer" });
        await Assert.That(apiReferences.Where(element => element.Attribute("Version") is not null)).IsEmpty();

        foreach (var projectPath in Directory.EnumerateFiles(
                     Path.Combine(RepositoryRoot, "src"),
                     "*.csproj",
                     SearchOption.AllDirectories)
                 .Where(path => !string.Equals(path, apiProjectPath, StringComparison.Ordinal)))
        {
            var project = XDocument.Load(projectPath);
            var unexpected = project.Descendants("PackageReference")
                .Select(element => element.Attribute("Include")?.Value)
                .Where(name => name?.StartsWith("Asp.Versioning.", StringComparison.Ordinal) is true)
                .ToArray();
            await Assert.That(unexpected).IsEmpty();
        }
    }

    [Test]
    public async Task MvcFoundation_UsesOnlyNonUrlVersionReadersAndMapsControllersOnce()
    {
        var versioningPath = Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.API/Platform/ControlPlaneApiVersioningExtensions.cs");
        await Assert.That(File.Exists(versioningPath)).IsTrue();
        if (!File.Exists(versioningPath))
        {
            return;
        }

        var versioning = await File.ReadAllTextAsync(versioningPath);
        var platform = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.API/Platform/ControlPlaneApiPlatformExtensions.cs"));
        var program = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.API/Program.cs"));

        await Assert.That(versioning).Contains("new ApiVersion(0, 1)");
        await Assert.That(versioning).Contains("AssumeDefaultVersionWhenUnspecified = true");
        await Assert.That(versioning).Contains("ReportApiVersions = true");
        await Assert.That(versioning).Contains("MediaTypeApiVersionReaderBuilder");
        await Assert.That(versioning).Contains("QueryStringApiVersionReader(\"api-version\")");
        await Assert.That(versioning).Contains("HeaderApiVersionReader(\"X-Api-Version\")");
        await Assert.That(versioning).Contains("SubstituteApiVersionInUrl = false");
        await Assert.That(versioning).DoesNotContain("UrlSegmentApiVersionReader");
        await Assert.That(platform).Contains("services.AddControllers()");
        await Assert.That(platform).Contains("services.AddControlPlaneApiVersioning()");
        await Assert.That(Count(program, "app.MapControllers()")).IsEqualTo(1);
        await Assert.That(program).DoesNotContain("v{version");
    }

    [Test]
    public async Task ControllerConventionFixture_RejectsMissingMetadata()
    {
        var source = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "tests/Event.ControlPlane.Architecture.Tests/Fixtures/Task10/MissingMetadataController.txt"));

        await Assert.That(ConventionViolations(source))
            .IsEquivalentTo(new[]
            {
                "MissingMetadataController: missing [ApiController]",
                "MissingMetadataController: missing API version metadata",
                "MissingMetadataController: action route is missing a stable name",
                "MissingMetadataController: action is missing EndpointSummary",
                "MissingMetadataController: action is missing EndpointDescription",
                "MissingMetadataController: action is missing ProducesResponseType"
            });
    }

    [Test]
    public async Task ControllerConventionFixture_RejectsVersionedRoute()
    {
        var source = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "tests/Event.ControlPlane.Architecture.Tests/Fixtures/Task10/VersionedRouteController.txt"));

        await Assert.That(ConventionViolations(source))
            .IsEquivalentTo(new[]
            {
                "VersionedRouteController: missing an explicit stable controller route"
            });
    }

    [Test]
    public async Task ControllerConventionFixture_RejectsRepositoryDispatch()
    {
        var source = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "tests/Event.ControlPlane.Architecture.Tests/Fixtures/Task10/DirectStoreController.txt"));

        await Assert.That(ConventionViolations(source))
            .IsEquivalentTo(new[]
            {
                "DirectStoreController: missing ISender dispatch",
                "DirectStoreController: action is missing ISender.Send dispatch",
                "DirectStoreController: injects a repository"
            });
    }

    [Test]
    public async Task ControllerConventionFixture_AcceptsVersionNeutralThinDispatch()
    {
        var source = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "tests/Event.ControlPlane.Architecture.Tests/Fixtures/Task10/VersionNeutralController.txt"));

        await Assert.That(ConventionViolations(source)).IsEmpty();
    }

    [Test]
    public async Task BusinessControllers_FollowTheMvcConventionWhenIntroduced()
    {
        var violations = new List<string>();
        foreach (var path in Directory.EnumerateFiles(
                     Path.Combine(RepositoryRoot, "src/Event.ControlPlane.API"),
                     "*Controller.cs",
                     SearchOption.AllDirectories)
                 .Where(path => !path.Contains(
                     $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}",
                     StringComparison.Ordinal)))
        {
            violations.AddRange(ConventionViolations(await File.ReadAllTextAsync(path)));
        }

        await Assert.That(violations).IsEmpty();
    }

    [Test]
    public async Task ControllerFirstStructure_HasOnlyExpectedBusinessControllersAndFrameworkMappings()
    {
        var apiRoot = Path.Combine(RepositoryRoot, "src/Event.ControlPlane.API");
        var sourcePaths = Directory.EnumerateFiles(apiRoot, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains(
                $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}",
                StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToArray();
        var sources = await Task.WhenAll(sourcePaths.Select(async path =>
            (Path: RelativePath(path), Source: await File.ReadAllTextAsync(path))));

        await Assert.That(sources
                .Where(item => item.Path.EndsWith("Controller.cs", StringComparison.Ordinal))
                .Select(item => item.Path))
            .IsEquivalentTo(ExpectedBusinessControllers);
        await Assert.That(sources
                .Where(item => HttpActionPattern().IsMatch(item.Source)
                    && !ExpectedBusinessControllers.Contains(item.Path, StringComparer.Ordinal))
                .Select(item => item.Path))
            .IsEmpty();
        await Assert.That(ControllerBaseClassDeclarations(sources))
            .IsEquivalentTo(ExpectedBusinessControllers.Select(path =>
                $"{path}: {Path.GetFileNameWithoutExtension(path)}"));
        await Assert.That(DirectBusinessRouteViolations(sources)).IsEmpty();

        var program = sources.Single(item => item.Path == "src/Event.ControlPlane.API/Program.cs").Source;
        await Assert.That(ProgramPipelineCallPattern().Matches(program)
                .Select(match => match.Groups[1].Value))
            .IsEquivalentTo(new[]
            {
                "MapControlPlaneHealthEndpoints",
                "MapControlPlaneTelemetryEndpoints",
                "MapControlPlaneOpenApi",
                "MapControllers",
                "ValidateMutationRelations"
            });
    }

    [Test]
    public async Task ControllerFirstFixture_RejectsMinimalBusinessRoute()
    {
        var path = Path.Combine(
            RepositoryRoot,
            "tests/Event.ControlPlane.Architecture.Tests/Fixtures/Task20/MinimalBusinessRoute.txt");
        var source = await File.ReadAllTextAsync(path);

        await Assert.That(DirectBusinessRouteViolations(new[] { (Path: path, Source: source) }))
            .IsEquivalentTo(new[]
            {
                $"{path}: MapGet",
                $"{path}: MapGroup"
            });
    }

    [Test]
    public async Task ControllerFirstFixture_RejectsIndirectMinimalBusinessRoutes()
    {
        var path = Path.Combine(
            RepositoryRoot,
            "tests/Event.ControlPlane.Architecture.Tests/Fixtures/Task20/IndirectMinimalBusinessRoutes.txt");
        var source = await File.ReadAllTextAsync(path);

        await Assert.That(DirectBusinessRouteViolations(new[] { (Path: path, Source: source) }))
            .IsEquivalentTo(new[]
            {
                $"{path}: MapGet",
                $"{path}: MapGet"
            });
    }

    [Test]
    public async Task ControllerFirstFixture_RecognizesBareVerbControllerInHiddenCs()
    {
        var fixturePath = Path.Combine(
            RepositoryRoot,
            "tests/Event.ControlPlane.Architecture.Tests/Fixtures/Task20/Hidden.cs.txt");
        const string logicalPath = "src/Event.ControlPlane.API/Hidden.cs";
        var source = await File.ReadAllTextAsync(fixturePath);

        await Assert.That(HttpActionPattern().Matches(source)).Count().IsEqualTo(1);
        await Assert.That(ControllerBaseClassDeclarations(new[] { (Path: logicalPath, Source: source) }))
            .IsEquivalentTo(new[] { $"{logicalPath}: HiddenController" });
    }

    [Test]
    public async Task BusinessControllerRoutesAndOperationNames_AreUnique()
    {
        var sources = await Task.WhenAll(ExpectedBusinessControllers.Select(async path =>
            await File.ReadAllTextAsync(Path.Combine(RepositoryRoot, path))));
        var routes = ControllerRouteEntries(sources);

        await Assert.That(routes).Count().IsEqualTo(85);
        await Assert.That(RouteUniquenessViolations(routes)).IsEmpty();
    }

    [Test]
    public async Task ControllerRouteFixture_RejectsDuplicateRouteAndOperationName()
    {
        var fixtureRoot = Path.Combine(
            RepositoryRoot,
            "tests/Event.ControlPlane.Architecture.Tests/Fixtures/Task20/DuplicateRoutes");
        var sources = await Task.WhenAll(Directory.EnumerateFiles(fixtureRoot, "*.txt")
            .Order(StringComparer.Ordinal)
            .Select(path => File.ReadAllTextAsync(path)));

        await Assert.That(RouteUniquenessViolations(ControllerRouteEntries(sources)))
            .IsEquivalentTo(new[]
            {
                "duplicate route GET /api/widgets/{id}",
                "duplicate operation name GetWidgets"
            });
    }

    private static string[] ConventionViolations(string source)
    {
        var controllerName = ControllerNamePattern().Match(source).Groups[1].Value;
        var violations = new List<string>();
        AddIfMissing(source.Contains("[ApiController]", StringComparison.Ordinal), "missing [ApiController]");
        AddIfMissing(
            source.Contains("[ApiVersion(", StringComparison.Ordinal)
            || source.Contains("[ApiVersionNeutral]", StringComparison.Ordinal),
            "missing API version metadata");

        var route = ControllerRoutePattern().Match(source).Groups[1].Value;
        AddIfMissing(
            route.StartsWith("api/", StringComparison.Ordinal)
            && !route.Contains("[controller]", StringComparison.Ordinal)
            && !route.Contains("version", StringComparison.OrdinalIgnoreCase)
            && !VersionSegmentPattern().IsMatch(route),
            "missing an explicit stable controller route");

        var actionCount = HttpActionPattern().Matches(source).Count;
        AddIfMissing(actionCount > 0, "missing HTTP actions");
        AddIfMissing(HttpActionWithNamePattern().Matches(source).Count == actionCount,
            "action route is missing a stable name");
        AddIfMissing(Count(source, "[EndpointSummary(") >= actionCount,
            "action is missing EndpointSummary");
        AddIfMissing(Count(source, "[EndpointDescription(") >= actionCount,
            "action is missing EndpointDescription");
        AddIfMissing(Count(source, "[ProducesResponseType(") >= actionCount,
            "action is missing ProducesResponseType");
        AddIfMissing(source.Contains("ISender", StringComparison.Ordinal), "missing ISender dispatch");
        AddIfMissing(Count(source, ".Send(") >= actionCount, "action is missing ISender.Send dispatch");
        AddIfMissing(!source.Contains("DbContext", StringComparison.Ordinal), "injects DbContext");
        AddIfMissing(!source.Contains("Repository", StringComparison.Ordinal), "injects a repository");

        return violations.ToArray();

        void AddIfMissing(bool condition, string message)
        {
            if (!condition)
            {
                violations.Add($"{controllerName}: {message}");
            }
        }
    }

    private static int Count(string source, string value) =>
        source.Split(value, StringSplitOptions.None).Length - 1;

    private static string[] DirectBusinessRouteViolations(
        IEnumerable<(string Path, string Source)> sources) =>
        sources.SelectMany(item => DirectBusinessRoutePattern().Matches(item.Source)
                .Select(match => $"{item.Path}: {match.Groups[1].Value}"))
            .ToArray();

    private static string[] ControllerBaseClassDeclarations(
        IEnumerable<(string Path, string Source)> sources) =>
        sources.SelectMany(item => ControllerBaseClassPattern().Matches(item.Source)
                .Select(match => $"{item.Path}: {match.Groups[1].Value}"))
            .ToArray();

    private static (string Route, string OperationName)[] ControllerRouteEntries(IEnumerable<string> sources) =>
        sources.SelectMany(source =>
        {
            var controllerRoute = ControllerRoutePattern().Match(source).Groups[1].Value.Trim('/');
            return HttpActionRoutePattern().Matches(source).Select(match =>
            {
                var actionRoute = match.Groups[2].Value.Trim('/');
                var route = string.IsNullOrEmpty(actionRoute)
                    ? $"/{controllerRoute}"
                    : $"/{controllerRoute}/{actionRoute}";
                route = RouteConstraintPattern().Replace(route, "{$1}");
                return (
                    Route: $"{match.Groups[1].Value.ToUpperInvariant()} {route}",
                    OperationName: match.Groups[3].Value);
            });
        }).ToArray();

    private static string[] RouteUniquenessViolations(
        IEnumerable<(string Route, string OperationName)> routes)
    {
        var entries = routes.ToArray();
        return entries.GroupBy(entry => entry.Route, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => $"duplicate route {group.Key}")
            .Concat(entries.GroupBy(entry => entry.OperationName, StringComparer.Ordinal)
                .Where(group => group.Count() > 1)
                .Select(group => $"duplicate operation name {group.Key}"))
            .ToArray();
    }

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

    [GeneratedRegex(@"\b(?:class|record\s+class)\s+(\w+Controller)\b", RegexOptions.CultureInvariant)]
    private static partial Regex ControllerNamePattern();

    [GeneratedRegex("\\[Route\\(\\\"([^\\\"]+)\\\"\\)\\]", RegexOptions.CultureInvariant)]
    private static partial Regex ControllerRoutePattern();

    [GeneratedRegex(@"\[Http(?:Get|Post|Put|Patch|Delete)(?=\s*(?:\(|\]))", RegexOptions.CultureInvariant)]
    private static partial Regex HttpActionPattern();

    [GeneratedRegex(@"\[Http(?:Get|Post|Put|Patch|Delete)\([^\]]*\bName\s*=", RegexOptions.CultureInvariant)]
    private static partial Regex HttpActionWithNamePattern();

    [GeneratedRegex(@"\.(Map(?:Get|Post|Put|Patch|Delete|Group))\s*\(", RegexOptions.CultureInvariant)]
    private static partial Regex DirectBusinessRoutePattern();

    [GeneratedRegex(@"(?m)^\s*(?:(?:public|internal|protected|private|sealed|abstract|partial)\s+)*class\s+([A-Za-z_][A-Za-z0-9_]*)\b[^\{;]*:\s*ControllerBase\b", RegexOptions.CultureInvariant)]
    private static partial Regex ControllerBaseClassPattern();

    [GeneratedRegex(@"\bapp\.(Map[A-Za-z0-9_]+|ValidateMutationRelations)\s*\(", RegexOptions.CultureInvariant)]
    private static partial Regex ProgramPipelineCallPattern();

    [GeneratedRegex(@"\[Http(Get|Post|Put|Patch|Delete)\(\s*\""([^\""\r\n]*)\""[^\]]*\bName\s*=\s*\""([^\""\r\n]+)\""\s*\)", RegexOptions.CultureInvariant)]
    private static partial Regex HttpActionRoutePattern();

    [GeneratedRegex(@"\{([^}:]+):[^}]+\}", RegexOptions.CultureInvariant)]
    private static partial Regex RouteConstraintPattern();

    [GeneratedRegex(@"(?:^|/)v(?:\{|\d)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex VersionSegmentPattern();
}
