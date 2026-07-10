// ABOUTME: Pins the imported Control Plane source structure before dependency decoupling begins.
// ABOUTME: Characterizes render-mode wiring, Razor RCL shape, public references, and generated-client debt.

namespace Event.ControlPlane.Migration.CharacterizationTests;

public sealed class ControlPlaneImportCharacterizationTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    [Test]
    public async Task BlazorHost_UsesInteractiveServerRenderModeWithClientAssembly()
    {
        var program = ReadImportedSource("src/Event.ControlPlane.Blazor/Program.cs");

        await Assert.That(program).Contains("builder.Services.AddRazorComponents()");
        await Assert.That(program).Contains(".AddInteractiveServerComponents();");
        await Assert.That(program).Contains("app.MapRazorComponents<App>()");
        await Assert.That(program).Contains(".AddInteractiveServerRenderMode()");
        await Assert.That(program).Contains(".AddAdditionalAssemblies(ControlPlaneClientAssembly.Value)");
    }

    [Test]
    public async Task ClientProject_RemainsHostNeutralRazorClassLibrary()
    {
        var project = ReadImportedSource("src/Event.ControlPlane.Client/Event.ControlPlane.Client.csproj");

        await Assert.That(project).Contains("<Project Sdk=\"Microsoft.NET.Sdk.Razor\">");
        await Assert.That(project).Contains("<SupportedPlatform Include=\"browser\" />");
        await Assert.That(project).DoesNotContain("<ProjectReference");
        await Assert.That(project).DoesNotContain("Microsoft.NET.Sdk.BlazorWebAssembly");
    }

    [Test]
    public async Task BlazorProject_CharacterizesPublicProjectReferencesAsMigrationDebt()
    {
        var project = ReadImportedSource("src/Event.ControlPlane.Blazor/Event.ControlPlane.Blazor.csproj");

        string[] expectedDebtReferences =
        [
            "..\\Event.ControlPlane.Client\\Event.ControlPlane.Client.csproj",
            "..\\Event.Web.BffHosting\\Event.Web.BffHosting.csproj",
            "..\\Explore.Secrets\\Explore.Secrets.csproj",
            "..\\Explore.ServiceDefaults\\Explore.ServiceDefaults.csproj",
        ];

        foreach (var reference in expectedDebtReferences)
        {
            await Assert.That(project).Contains($"<ProjectReference Include=\"{reference}\" />");
        }
    }

    [Test]
    public async Task GeneratedEventApiClient_RemainsCheckedInMigrationDebt()
    {
        var generatedClientPath = Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Blazor/Clients/EventApiClient.g.cs");
        var project = ReadImportedSource("src/Event.ControlPlane.Blazor/Event.ControlPlane.Blazor.csproj");

        await Assert.That(File.Exists(generatedClientPath)).IsTrue();
        await Assert.That(new FileInfo(generatedClientPath).Length).IsGreaterThan(5_000_000);
        await Assert.That(project).Contains("<Compile Update=\"Clients\\EventApiClient.g.cs\">");
        await Assert.That(project).Contains("<AutoGen>true</AutoGen>");
        await Assert.That(project).Contains("<DependentUpon>nswag.json</DependentUpon>");
    }

    private static string ReadImportedSource(string relativePath)
    {
        var path = Path.Combine(RepositoryRoot, relativePath);
        return File.Exists(path)
            ? File.ReadAllText(path)
            : throw new FileNotFoundException($"Expected imported source file is missing: {relativePath}", path);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Event.ControlPlane.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate Event.ControlPlane.slnx from test output directory.");
    }
}
