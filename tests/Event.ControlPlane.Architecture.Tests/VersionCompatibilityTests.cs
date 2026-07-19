// ABOUTME: Guards mandatory dependency version ownership, compatibility gates, and bounded upgrades.
// ABOUTME: Rejects mutable pins and unsupported automatic-major or rollback claims.

using System.Text.Json;
using System.Text.RegularExpressions;

namespace Event.ControlPlane.Architecture.Tests;

public sealed class VersionCompatibilityTests
{
    [Test]
    public async Task OpenApiGeneration_ExercisesTheDevelopmentDocumentationHost()
    {
        string root = FindRepositoryRoot();
        string generator = await File.ReadAllTextAsync(
            Path.Combine(root, "scripts/generate-control-plane-contracts.sh"));
        string apiProgram = await File.ReadAllTextAsync(
            Path.Combine(root, "src/Event.ControlPlane.API/Program.cs"));

        await Assert.That(generator)
            .Contains("DOTNET_ENVIRONMENT=Development ASPNETCORE_ENVIRONMENT=Development");
        await Assert.That(apiProgram).DoesNotContain("UseDefaultServiceProvider");
    }

    [Test]
    public async Task MandatoryDependencyVersions_AreOwnedPinnedAndCompatibilityGated()
    {
        string root = FindRepositoryRoot();
        string matrixPath = Path.Combine(root, "deploy/versions/mandatory-dependencies.json");
        string guidePath = Path.Combine(root, "docs/VERSION_COMPATIBILITY.md");
        string checkPath = Path.Combine(root, "scripts/check-mandatory-dependency-versions.sh");

        await Assert.That(File.Exists(matrixPath)).IsTrue();
        await Assert.That(File.Exists(guidePath)).IsTrue();
        await Assert.That(File.Exists(checkPath)).IsTrue();

        using JsonDocument matrix = JsonDocument.Parse(await File.ReadAllTextAsync(matrixPath));
        JsonElement rootElement = matrix.RootElement;
        await Assert.That(rootElement.GetProperty("schemaVersion").GetInt32()).IsEqualTo(1);

        string[] required = ["dotnet", "aspire", "postgresql", "keycloak", "cerbos", "svix", "openapi"];
        JsonElement components = rootElement.GetProperty("components");
        foreach (string name in required)
        {
            JsonElement component = components.GetProperty(name);
            await Assert.That(component.GetProperty("owner").GetString()).IsNotNull().And.IsNotEmpty();
            await Assert.That(component.GetProperty("cadence").GetString()).IsNotNull().And.IsNotEmpty();
            await Assert.That(component.GetProperty("compatibilityGate").GetString()).IsNotNull().And.IsNotEmpty();
            await Assert.That(component.GetProperty("rollbackBoundary").GetString()).IsNotNull().And.IsNotEmpty();
        }

        string matrixText = await File.ReadAllTextAsync(matrixPath);
        string guide = await File.ReadAllTextAsync(guidePath);
        string check = await File.ReadAllTextAsync(checkPath);
        string appHost = await File.ReadAllTextAsync(Path.Combine(root, "src/Event.ControlPlane.AppHost/Program.cs"));
        string topology = await File.ReadAllTextAsync(Path.Combine(root, "deploy/coolify/control-plane-topologies.json"));
        string packages = await File.ReadAllTextAsync(Path.Combine(root, "Directory.Packages.props"));
        string global = await File.ReadAllTextAsync(Path.Combine(root, "global.json"));
        string tools = await File.ReadAllTextAsync(Path.Combine(root, "dotnet-tools.json"));
        string bundle = (await File.ReadAllTextAsync(Path.Combine(root, "policies/cerbos/BUNDLE_VERSION"))).Trim();
        string openApi = await File.ReadAllTextAsync(Path.Combine(root, "src/Event.ControlPlane.API/schemas/openapi.json"));

        await Assert.That(matrixText).Contains("10.0.301");
        await Assert.That(global).Contains("10.0.301");
        await Assert.That(global).Contains("\"rollForward\": \"disable\"");
        await Assert.That(matrixText).Contains("13.4.6");
        await Assert.That(packages).Contains("Aspire.Hosting.Testing\" Version=\"13.4.6");
        await Assert.That(matrixText).Contains("postgres:18-alpine@sha256:");
        await Assert.That(topology).Contains("postgres:18-alpine@sha256:");
        await Assert.That(appHost).Contains("\"postgres\", \"18-alpine\"");
        await Assert.That(matrixText).Contains("quay.io/keycloak/keycloak:26.5.2@sha256:");
        await Assert.That(appHost + topology).Contains("26.5.2");
        await Assert.That(matrixText).Contains("busybox:1.37.0@sha256:");
        await Assert.That(matrixText).Contains(bundle);
        await Assert.That(matrixText).Contains("Cerbos.Sdk\": \"1.10.2");
        await Assert.That(packages).Contains("Cerbos.Sdk\" Version=\"1.10.2");
        await Assert.That(matrixText).Contains("svix-server@sha256:");
        await Assert.That(appHost + topology).Contains("svix-server@sha256:");
        await Assert.That(matrixText).Contains("14.6.3");
        await Assert.That(tools).Contains("14.6.3");
        await Assert.That(openApi).Contains("\"openapi\": \"3.1.1\"");

        foreach (string requiredTerm in new[]
        {
            "one component at a time", "pre-rollout", "real provider", "whole-release rollback",
            "database rollback is not assumed", "no automatic major", "scripts/check-mandatory-dependency-versions.sh"
        })
        {
            await Assert.That(guide).Contains(requiredTerm);
        }

        await Assert.That(check).Contains("check-cerbos-policies.sh");
        await Assert.That(check).Contains("check-generated-contracts.sh");
        await Assert.That(check).Contains("PlatformDependencies.IntegrationTests");
        await Assert.That(Regex.IsMatch(
            matrixText + guide,
            "(:latest|enable automatic major|roll back any database)",
            RegexOptions.IgnoreCase)).IsFalse();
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
