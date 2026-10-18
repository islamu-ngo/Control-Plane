// ABOUTME: Enforces the private repository source, container, and generated-client boundaries.
// ABOUTME: Prevents public Event runtime references and stale generated clients from returning.

namespace Event.ControlPlane.Blazor.IntegrationTests;

public sealed class PrivateHostBoundaryTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    [Test]
    public async Task ProductionSources_ContainNoPublicEventRuntimeReferences()
    {
        string[] forbidden =
        [
            "Event.Web.BffHosting",
            "Explore.Secrets",
            "Explore.ServiceDefaults",
            "using Explore.",
            "ExploreApi",
            "AddInfisical",
            "MapReverseProxy"
        ];
        var files = Directory.EnumerateFiles(
                Path.Combine(RepositoryRoot, "src"),
                "*",
                SearchOption.AllDirectories)
            .Where(IsReviewedProductionFile)
            .ToArray();

        foreach (var file in files)
        {
            var source = await File.ReadAllTextAsync(file);
            foreach (var reference in forbidden)
            {
                await Assert.That(source).DoesNotContain(reference);
            }
        }
    }

    [Test]
    public async Task Dockerfile_UsesExistingRepoRootPrivateProjectPathsOnly()
    {
        var dockerfile = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Blazor/Dockerfile"));
        string[] projectPaths =
        [
            "src/Event.ControlPlane.Blazor/Event.ControlPlane.Blazor.csproj",
            "src/Event.ControlPlane.Client/Event.ControlPlane.Client.csproj",
            "src/Event.ControlPlane.ServiceDefaults/Event.ControlPlane.ServiceDefaults.csproj"
        ];

        foreach (var projectPath in projectPaths)
        {
            await Assert.That(File.Exists(Path.Combine(RepositoryRoot, projectPath))).IsTrue();
            await Assert.That(dockerfile).Contains(projectPath);
        }

        await Assert.That(dockerfile).DoesNotContain("dotnet-tools.json");
        await Assert.That(dockerfile).DoesNotContain("dotnet tool restore");
        await Assert.That(dockerfile).DoesNotContain("LuckyPenny");
        await Assert.That(dockerfile).DoesNotContain("Event.Web.BffHosting");
        await Assert.That(dockerfile).DoesNotContain("Explore.");
    }

    [Test]
    public async Task GeneratedClient_UsesPrivateControlPlaneSchemaOnly()
    {
        var privateClientPath = Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Blazor/Clients/ControlPlaneApiClient.g.cs");
        var legacyClientPath = Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Blazor/Clients/EventApiClient.g.cs");
        var generatorPath = Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Blazor/nswag.json");
        var source = await File.ReadAllTextAsync(privateClientPath);
        var generator = await File.ReadAllTextAsync(generatorPath);

        await Assert.That(File.Exists(legacyClientPath)).IsFalse();
        await Assert.That(source).Contains("interface IControlPlaneApiClient");
        await Assert.That(source).Contains("namespace Event.ControlPlane.Blazor.Api");
        await Assert.That(generator).Contains("../Event.ControlPlane.API/schemas/openapi.json");
        await Assert.That(generator).DoesNotContain("EventApiClient");
    }

    [Test]
    public async Task HostRoot_RedirectsToCanonicalOverviewRoute()
    {
        var home = await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Blazor/Components/Pages/ControlPlaneHome.razor"));

        await Assert.That(home).Contains("Navigation.NavigateTo(ControlPlaneRoutes.Overview, replace: true)");
        await Assert.That(home).DoesNotContain("Navigation.NavigateTo(ControlPlaneRoutes.Fleet");
    }

    private static bool IsReviewedProductionFile(string path)
    {
        if (path.EndsWith("EventApiClient.g.cs", StringComparison.Ordinal)
            || path.EndsWith("nswag.json", StringComparison.Ordinal)
            || path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
            || path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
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
}
