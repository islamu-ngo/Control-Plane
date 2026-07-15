// ABOUTME: Guards the executable outage and recovery matrix for every mandatory platform dependency.
// ABOUTME: Requires real-provider evidence and rejects fallback, cached-success, or secret-bearing diagnostics.

using System.Text.Json;

namespace Event.ControlPlane.Architecture.Tests;

public sealed class MandatoryFailureMatrixTests
{
    [Test]
    public async Task MandatoryFailureMatrix_CoversEveryDependencyWithoutDowngrade()
    {
        string root = FindRepositoryRoot();
        string matrixPath = Path.Combine(root, "deploy/operations/mandatory-failure-matrix.json");
        string checkerPath = Path.Combine(root, "scripts/check-mandatory-failure-matrix.sh");

        await Assert.That(File.Exists(matrixPath)).IsTrue();
        await Assert.That(File.Exists(checkerPath)).IsTrue();

        using JsonDocument document = JsonDocument.Parse(await File.ReadAllTextAsync(matrixPath));
        JsonElement matrix = document.RootElement;
        await Assert.That(matrix.GetProperty("schemaVersion").GetInt32()).IsEqualTo(1);
        string[] dependencies = matrix.GetProperty("dependencies")
            .EnumerateObject().Select(item => item.Name).Order(StringComparer.Ordinal).ToArray();
        await Assert.That(dependencies).IsEquivalentTo([
            "cerbos", "coolify", "credentials", "keycloak", "postgresql", "svix"
        ]);

        foreach (JsonProperty dependency in matrix.GetProperty("dependencies").EnumerateObject())
        {
            JsonElement value = dependency.Value;
            await Assert.That(value.GetProperty("outage").GetString()).IsNotEmpty();
            await Assert.That(value.GetProperty("recovery").GetString()).IsNotEmpty();
            await Assert.That(value.GetProperty("evidence").GetString()).IsNotEmpty();
            await Assert.That(value.GetProperty("failureMode").GetString()).IsNotEmpty();
        }

        string checker = await File.ReadAllTextAsync(checkerPath);
        await Assert.That(checker).Contains("Event.ControlPlane.API.IntegrationTests.csproj");
        await Assert.That(checker).Contains("Event.ControlPlane.Infrastructure.IntegrationTests.csproj");
        await Assert.That(checker).Contains("Event.ControlPlane.PlatformDependencies.IntegrationTests.csproj");

        string all = await File.ReadAllTextAsync(matrixPath) + checker;
        await Assert.That(all).Contains("stale-policy-version");
        await Assert.That(all).Contains("lost-response-ambiguous");
        await Assert.That(all).Contains("same-process-recovery");
        await Assert.That(all).Contains("secret-safe");
        await Assert.That(all).DoesNotContain("fallback-to-local");
        await Assert.That(all).DoesNotContain("cached-allow");
        await Assert.That(all).DoesNotContain("log-secret");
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
