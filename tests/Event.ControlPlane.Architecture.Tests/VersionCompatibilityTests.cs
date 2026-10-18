// ABOUTME: Guards mandatory dependency version ownership, compatibility gates, and bounded upgrades.
// ABOUTME: Rejects mutable pins and unsupported automatic-major or rollback claims.

using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Event.ControlPlane.Architecture.Tests;

public sealed class VersionCompatibilityTests
{
    [Test]
    public async Task OpenApiGeneration_ExercisesTheDevelopmentDocumentationHost()
    {
        string root = FindRepositoryRoot();
        string generator = await File.ReadAllTextAsync(
            Path.Combine(root, "build/Contracts.proj"));
        string apiProgram = await File.ReadAllTextAsync(
            Path.Combine(root, "src/Event.ControlPlane.API/Program.cs"));

        await Assert.That(generator)
            .Contains("DOTNET_ENVIRONMENT=Development;ASPNETCORE_ENVIRONMENT=Development");
        await Assert.That(apiProgram).DoesNotContain("UseDefaultServiceProvider");
    }

    [Test]
    public async Task MandatoryDependencyVersions_AreOwnedPinnedAndCompatibilityGated()
    {
        string root = FindRepositoryRoot();
        string matrixPath = Path.Combine(root, "deploy/versions/mandatory-dependencies.json");
        string guidePath = Path.Combine(root, "docs/VERSION_COMPATIBILITY.md");

        await Assert.That(File.Exists(matrixPath)).IsTrue();
        await Assert.That(File.Exists(guidePath)).IsTrue();

        using JsonDocument matrix = JsonDocument.Parse(await File.ReadAllTextAsync(matrixPath));
        JsonElement rootElement = matrix.RootElement;
        await Assert.That(rootElement.GetProperty("schemaVersion").GetInt32()).IsEqualTo(1);

        string[] required =
        [
            "dotnet", "aspire", "postgresql", "keycloak", "cerbos", "svix", "openapi",
            "observability"
        ];
        JsonElement components = rootElement.GetProperty("components");
        await Assert.That(components.EnumerateObject().Select(item => item.Name).ToArray()).IsEquivalentTo(required);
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
        JsonElement observability = components.GetProperty("observability");
        foreach (string imageProperty in new[] { "prometheusImage", "otelCollectorImage" })
        {
            string image = observability.GetProperty(imageProperty).GetString()!;
            await Assert.That(Regex.IsMatch(
                image,
                ":v?[0-9]+\\.[0-9]+\\.[0-9]+@sha256:[0-9a-f]{64}$",
                RegexOptions.CultureInvariant)).IsTrue();
        }
        foreach (string digestProperty in new[]
                 {
                     "prometheusLinuxAmd64Digest", "otelCollectorLinuxAmd64Digest"
                 })
        {
            await Assert.That(Regex.IsMatch(
                observability.GetProperty(digestProperty).GetString()!,
                "^sha256:[0-9a-f]{64}$",
                RegexOptions.CultureInvariant)).IsTrue();
        }

        foreach (string requiredTerm in new[]
        {
            "one component at a time", "pre-rollout", "real provider", "whole-release rollback",
            "database rollback is not assumed", "no automatic major", "dotnet test"
        })
        {
            await Assert.That(guide).Contains(requiredTerm);
        }

        await Assert.That(Regex.IsMatch(
            matrixText + guide,
            "(:latest|enable automatic major|roll back any database)",
            RegexOptions.IgnoreCase)).IsFalse();
    }

    [Test]
    public async Task ReleasePins_AgreeAcrossBuildDeploymentAndTools()
    {
        string root = FindRepositoryRoot();
        using JsonDocument matrix = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "deploy/versions/mandatory-dependencies.json")));
        JsonElement components = matrix.RootElement.GetProperty("components");
        string Pin(string component, string property) => components.GetProperty(component).GetProperty(property).GetString()!;
        using JsonDocument global = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "global.json")));
        await Assert.That(global.RootElement.GetProperty("sdk").GetProperty("version").GetString()).IsEqualTo(Pin("dotnet", "sdk"));
        await Assert.That(global.RootElement.GetProperty("sdk").GetProperty("rollForward").GetString()).IsEqualTo("disable");

        var packages = XDocument.Load(Path.Combine(root, "Directory.Packages.props")).Descendants("PackageVersion")
            .ToDictionary(item => item.Attribute("Include")!.Value, item => item.Attribute("Version")!.Value, StringComparer.Ordinal);
        foreach ((string package, string version) in new[]
                 {
                     ("Aspire.Hosting.PostgreSQL", Pin("aspire", "hosting")),
                     ("Aspire.Hosting.Testing", Pin("aspire", "hosting")),
                     ("Microsoft.EntityFrameworkCore", Pin("postgresql", "entityFrameworkCore")),
                     ("Microsoft.EntityFrameworkCore.Design", Pin("postgresql", "entityFrameworkCore")),
                     ("Microsoft.EntityFrameworkCore.Relational", Pin("postgresql", "entityFrameworkCore")),
                     ("Npgsql.EntityFrameworkCore.PostgreSQL", Pin("postgresql", "npgsql")),
                     ("Cerbos.Sdk", Pin("cerbos", "Cerbos.Sdk"))
                 })
            await Assert.That(packages[package]).IsEqualTo(version);

        foreach (string project in new[] { "API", "Blazor", "MigrationService" })
        {
            string dockerfile = File.ReadAllText(Path.Combine(root, $"src/Event.ControlPlane.{project}/Dockerfile"));
            await Assert.That(dockerfile).Contains(Pin("dotnet", "sdkImage"));
            await Assert.That(dockerfile).Contains(Pin("dotnet", "runtimeImage"));
        }

        foreach ((string component, string property, string[] files) in new[]
                 {
                     ("postgresql", "image", new[] { "compose.production.yaml", "deploy/coolify/control-plane-topologies.json" }),
                     ("keycloak", "image", new[] { "deploy/coolify/control-plane-topologies.json", "docker/keycloak/Dockerfile.provisioner" }),
                     ("keycloak", "provisionerImage", new[] { "docker/keycloak/Dockerfile.provisioner" }),
                     ("cerbos", "serverImage", new[] { "compose.production.yaml", "deploy/coolify/control-plane-topologies.json", "src/Event.ControlPlane.AppHost/Program.cs" }),
                     ("cerbos", "policyBundle", new[] { "policies/cerbos/BUNDLE_VERSION", "compose.production.yaml", "deploy/coolify/control-plane-topologies.json", "src/Event.ControlPlane.AppHost/Program.cs" }),
                     ("svix", "serverImage", new[] { "deploy/coolify/control-plane-topologies.json", "src/Event.ControlPlane.AppHost/Program.cs" })
                 })
            foreach (string file in files)
                await Assert.That(File.ReadAllText(Path.Combine(root, file))).Contains(Pin(component, property));

        string validationImage = matrix.RootElement.GetProperty("releaseImages").GetProperty("productionValidationBase").GetString()!;
        await Assert.That(File.ReadAllText(Path.Combine(root, "docker/production-validation/Dockerfile"))).Contains(validationImage);
        string[] images = [Pin("dotnet", "sdkImage"), Pin("dotnet", "runtimeImage"), Pin("postgresql", "image"),
            Pin("keycloak", "image"), Pin("keycloak", "provisionerImage"), Pin("cerbos", "serverImage"),
            Pin("svix", "serverImage"), Pin("observability", "prometheusImage"), Pin("observability", "otelCollectorImage"), validationImage];
        foreach (string image in images)
            await Assert.That(Regex.IsMatch(image, "@sha256:[0-9a-f]{64}$", RegexOptions.CultureInvariant)).IsTrue();
        foreach (string file in new[] { "deploy/versions/mandatory-dependencies.json", "compose.production.yaml",
                     "deploy/coolify/control-plane-topologies.json", "src/Event.ControlPlane.AppHost/Program.cs" })
            await Assert.That(Regex.IsMatch(File.ReadAllText(Path.Combine(root, file)), ":(latest|edge)([\"\\s]|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)).IsFalse();

        using JsonDocument tools = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "dotnet-tools.json")));
        await Assert.That(tools.RootElement.GetProperty("tools").GetProperty("nswag.consolecore").GetProperty("version").GetString())
            .IsEqualTo(Pin("openapi", "nswag"));
        using JsonDocument schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "src/Event.ControlPlane.API/schemas/openapi.json")));
        await Assert.That(schema.RootElement.GetProperty("openapi").GetString()).IsEqualTo(Pin("openapi", "schema"));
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
