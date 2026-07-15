// ABOUTME: Protects the private Control Plane host and generated-client boundary after decoupling.
// ABOUTME: Characterizes Interactive Server composition, the Razor RCL, and frozen client provenance.

using System.Security.Cryptography;
using System.Text.Json;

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
    public async Task BlazorProject_ReferencesOnlyPrivateClientAndServiceDefaultsProjects()
    {
        var project = ReadImportedSource("src/Event.ControlPlane.Blazor/Event.ControlPlane.Blazor.csproj");

        await Assert.That(project).Contains(
            "<ProjectReference Include=\"..\\Event.ControlPlane.Client\\Event.ControlPlane.Client.csproj\" />");
        await Assert.That(project).Contains(
            "<ProjectReference Include=\"..\\Event.ControlPlane.ServiceDefaults\\Event.ControlPlane.ServiceDefaults.csproj\" />");
        await Assert.That(project).DoesNotContain("Event.Web.BffHosting");
        await Assert.That(project).DoesNotContain("Explore.Secrets");
        await Assert.That(project).DoesNotContain("Explore.ServiceDefaults");
    }

    [Test]
    public async Task GeneratedControlPlaneApiClient_IsFrozenByApprovedSha256Guard()
    {
        var generatedClientPath = Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Blazor/Clients/ControlPlaneApiClient.g.cs");
        var project = ReadImportedSource("src/Event.ControlPlane.Blazor/Event.ControlPlane.Blazor.csproj");
        var nswag = ReadImportedSource("src/Event.ControlPlane.Blazor/nswag.json");
        var contractCheck = ReadImportedSource("scripts/check-generated-contracts.sh");
        using JsonDocument provenance = JsonDocument.Parse(
            ReadImportedSource("deploy/provenance/public-private-boundary.json"));
        JsonElement approvedArtifact = provenance.RootElement
            .GetProperty("privateRepository")
            .GetProperty("generatedArtifacts")
            .EnumerateArray()
            .Single(artifact => artifact.GetProperty("path").GetString()
                == "src/Event.ControlPlane.Blazor/Clients/ControlPlaneApiClient.g.cs");
        string approvedHash = approvedArtifact.GetProperty("sha256").GetString()
            ?? throw new InvalidOperationException("The approved generated-client hash is missing.");
        long approvedBytes = approvedArtifact.GetProperty("bytes").GetInt64();
        var actualHash = Convert.ToHexString(
            SHA256.HashData(await File.ReadAllBytesAsync(generatedClientPath))).ToLowerInvariant();

        await Assert.That(File.Exists(generatedClientPath)).IsTrue();
        await Assert.That(new FileInfo(generatedClientPath).Length).IsEqualTo(approvedBytes);
        await Assert.That(actualHash).IsEqualTo(approvedHash);
        await Assert.That(project).Contains("<Compile Update=\"Clients\\ControlPlaneApiClient.g.cs\">");
        await Assert.That(project).Contains("<AutoGen>true</AutoGen>");
        await Assert.That(project).Contains("<DependentUpon>nswag.json</DependentUpon>");
        await Assert.That(nswag).Contains("\"className\": \"ControlPlaneApiClient\"");
        await Assert.That(nswag).Contains("\"output\": \"Clients/ControlPlaneApiClient.g.cs\"");
        await Assert.That(contractCheck).Contains(
            "src/Event.ControlPlane.Blazor/Clients/ControlPlaneApiClient.g.cs");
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
