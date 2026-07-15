// ABOUTME: Enforces the Control Plane's non-URL MVC versioning and controller metadata conventions.
// ABOUTME: Uses isolated fixtures until the business endpoint modules are converted to controllers.

using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Event.ControlPlane.Architecture.Tests;

public sealed partial class MvcControllerConventionTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();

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

    [GeneratedRegex(@"\[Http(?:Get|Post|Put|Patch|Delete)\(", RegexOptions.CultureInvariant)]
    private static partial Regex HttpActionPattern();

    [GeneratedRegex(@"\[Http(?:Get|Post|Put|Patch|Delete)\([^\]]*\bName\s*=", RegexOptions.CultureInvariant)]
    private static partial Regex HttpActionWithNamePattern();

    [GeneratedRegex(@"(?:^|/)v(?:\{|\d)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex VersionSegmentPattern();
}
