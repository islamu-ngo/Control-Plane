// ABOUTME: Verifies private Control Plane provenance without coupling either repository's build graph.
// ABOUTME: Keeps historical import receipts immutable and current generated artifacts reproducible.

using System.Security.Cryptography;
using System.Text.Json;

namespace Event.ControlPlane.Architecture.Tests;

public sealed class PublicPrivateBoundaryTests
{
    [Test]
    public async Task Boundary_HasNoCrossRepositoryReferencesAndCurrentGeneratedEvidence()
    {
        string root = FindRepositoryRoot();
        string contractPath = Path.Combine(root, "deploy/provenance/public-private-boundary.json");
        string checkerPath = Path.Combine(root, "scripts/check-public-private-boundary.sh");

        await Assert.That(File.Exists(contractPath)).IsTrue();
        await Assert.That(File.Exists(checkerPath)).IsTrue();

        using JsonDocument document = JsonDocument.Parse(await File.ReadAllTextAsync(contractPath));
        JsonElement contract = document.RootElement;
        await Assert.That(contract.GetProperty("schemaVersion").GetInt32()).IsEqualTo(1);
        await Assert.That(contract.GetProperty("publicRepository").GetProperty("dependencyOnPrivate").GetString())
            .IsEqualTo("forbidden");
        await Assert.That(contract.GetProperty("privateRepository").GetProperty("dependencyOnPublicSource").GetString())
            .IsEqualTo("none");
        await Assert.That(contract.GetProperty("sharedExtraction").GetProperty("decision").GetString())
            .IsEqualTo("requires-separate-approval-and-genuine-reuse");
        await Assert.That(contract.GetProperty("externalContributions").GetProperty("claVersion").GetString())
            .IsEqualTo("1.0");
        await Assert.That(contract.GetProperty("externalContributions").GetProperty("legalStatus").GetString())
            .IsEqualTo("operational-draft-pending-legal-review");

        string contractSource = await File.ReadAllTextAsync(contractPath);
        await Assert.That(contractSource).Contains("Event.ControlPlane.Blazor.manifest.csv");
        await Assert.That(contractSource).Contains("Event.ControlPlane.Client.manifest.csv");

        foreach (JsonElement artifact in contract.GetProperty("privateRepository").GetProperty("generatedArtifacts").EnumerateArray())
        {
            string relativePath = artifact.GetProperty("path").GetString()!;
            byte[] bytes = await File.ReadAllBytesAsync(Path.Combine(root, relativePath));
            await Assert.That(bytes.LongLength).IsEqualTo(artifact.GetProperty("bytes").GetInt64());
            await Assert.That(Convert.ToHexStringLower(SHA256.HashData(bytes)))
                .IsEqualTo(artifact.GetProperty("sha256").GetString());
        }

        string projects = string.Join('\n', await Task.WhenAll(
            Directory.GetFiles(root, "*.csproj", SearchOption.AllDirectories)
                .Select(file => File.ReadAllTextAsync(file))));
        await Assert.That(projects).DoesNotContain("../Event/");
        await Assert.That(projects).DoesNotContain("Event-Control-Plane");

        string checker = await File.ReadAllTextAsync(checkerPath);
        foreach (string required in new[]
        {
            "legal/CLA.md", "sha256sum", "ProjectReference",
            "requires-separate-approval-and-genuine-reuse"
        })
        {
            await Assert.That(checker).Contains(required);
        }

        string guide = await File.ReadAllTextAsync(Path.Combine(root, "docs/PUBLIC_PRIVATE_BOUNDARY.md"));
        await Assert.That(guide).Contains("separate approval");
        await Assert.That(guide).Contains("genuine reuse");
        await Assert.That(guide).Contains("CLA v1.0");
        await Assert.That(guide).Contains("pending legal review");
    }

    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "Event.ControlPlane.slnx")))
        {
            current = current.Parent;
        }

        return current?.FullName
            ?? throw new InvalidOperationException("Repository root was not found.");
    }
}
