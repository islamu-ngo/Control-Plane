// ABOUTME: Derives each production Docker build graph from its project-reference closure.
// ABOUTME: Locks exact SDK, immutable base images, non-root users, and migrator writable mounts.

using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Event.ControlPlane.Architecture.Tests;

public sealed class ReleaseImageIntegrityTests
{
    private static readonly string[] ApplicationDockerfiles =
    [
        "src/Event.ControlPlane.API/Dockerfile",
        "src/Event.ControlPlane.Blazor/Dockerfile",
        "src/Event.ControlPlane.MigrationService/Dockerfile",
    ];

    private static readonly string[] ProductionDockerfiles =
    [
        .. ApplicationDockerfiles,
        "docker/keycloak/Dockerfile.provisioner",
        "docker/production-validation/Dockerfile",
    ];

    [Test]
    public async Task ReleaseInputs_PinExactSdkAndImmutableBaseImages()
    {
        string root = FindRepositoryRoot();
        using JsonDocument global = JsonDocument.Parse(
            await File.ReadAllTextAsync(Path.Combine(root, "global.json")));
        using JsonDocument versions = JsonDocument.Parse(
            await File.ReadAllTextAsync(Path.Combine(root, "deploy/versions/mandatory-dependencies.json")));
        JsonElement sdk = global.RootElement.GetProperty("sdk");
        JsonElement components = versions.RootElement.GetProperty("components");
        string sdkImage = components.GetProperty("dotnet").GetProperty("sdkImage").GetString()!;
        string runtimeImage = components.GetProperty("dotnet").GetProperty("runtimeImage").GetString()!;

        await Assert.That(sdk.GetProperty("version").GetString()).IsEqualTo("10.0.301");
        await Assert.That(sdk.GetProperty("rollForward").GetString()).IsEqualTo("disable");

        foreach (string relativePath in ProductionDockerfiles)
        {
            string source = await File.ReadAllTextAsync(Path.Combine(root, relativePath));
            foreach (string imageDeclaration in source.Split('\n').Where(line => line.StartsWith("FROM ", StringComparison.Ordinal)))
            {
                string image = imageDeclaration.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1];
                if (!image.Contains('/', StringComparison.Ordinal) && !image.Contains(':', StringComparison.Ordinal))
                {
                    continue;
                }

                await Assert.That(Regex.IsMatch(
                    image,
                    "@sha256:[0-9a-f]{64}$",
                    RegexOptions.CultureInvariant)).IsTrue();
            }
        }

        foreach (string relativePath in ApplicationDockerfiles)
        {
            string source = await File.ReadAllTextAsync(Path.Combine(root, relativePath));
            await Assert.That(source).Contains(sdkImage);
            await Assert.That(source).Contains(runtimeImage);
            await Assert.That(source).Contains("dotnet restore");
            await Assert.That(source).Contains("--locked-mode");
            await Assert.That(source).Contains("--no-restore");
        }

        string compose = await File.ReadAllTextAsync(Path.Combine(root, "compose.production.yaml"));
        string provisioner = await File.ReadAllTextAsync(Path.Combine(root, ProductionDockerfiles[3]));
        string validation = await File.ReadAllTextAsync(Path.Combine(root, ProductionDockerfiles[4]));
        await Assert.That(compose).Contains(components.GetProperty("postgresql").GetProperty("image").GetString()!);
        await Assert.That(provisioner).Contains(components.GetProperty("keycloak").GetProperty("provisionerImage").GetString()!);
        await Assert.That(validation).Contains(
            versions.RootElement.GetProperty("releaseImages").GetProperty("productionValidationBase").GetString()!);
    }

    [Test]
    public async Task ApplicationDockerBuildGraphs_ContainEveryProjectReferenceInput()
    {
        string root = FindRepositoryRoot();
        var roots = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["src/Event.ControlPlane.API/Dockerfile"] = "src/Event.ControlPlane.API/Event.ControlPlane.API.csproj",
            ["src/Event.ControlPlane.Blazor/Dockerfile"] = "src/Event.ControlPlane.Blazor/Event.ControlPlane.Blazor.csproj",
            ["src/Event.ControlPlane.MigrationService/Dockerfile"] = "src/Event.ControlPlane.MigrationService/Event.ControlPlane.MigrationService.csproj",
        };

        foreach ((string dockerfilePath, string projectPath) in roots)
        {
            string dockerfile = await File.ReadAllTextAsync(Path.Combine(root, dockerfilePath));
            foreach (string project in ProjectReferenceClosure(root, projectPath))
            {
                string projectDirectory = Path.GetDirectoryName(project)!.Replace('\\', '/');
                await Assert.That(dockerfile).Contains($"COPY [\"{project}\", \"{projectDirectory}/\"]");
                await Assert.That(dockerfile).Contains($"COPY [\"{projectDirectory}/packages.lock.json\", \"{projectDirectory}/\"]");
                await Assert.That(dockerfile).Contains($"COPY [\"{projectDirectory}/\", \"{projectDirectory}/\"]");
            }
        }
    }

    [Test]
    public async Task ProductionImages_UseNonRootRuntimeUsersAndProcessAppropriateHealth()
    {
        string root = FindRepositoryRoot();
        var expectedUsers = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ProductionDockerfiles[0]] = "$APP_UID",
            [ProductionDockerfiles[1]] = "$APP_UID",
            [ProductionDockerfiles[2]] = "$APP_UID",
            [ProductionDockerfiles[3]] = "1000",
            [ProductionDockerfiles[4]] = "65532:65532",
        };
        foreach ((string dockerfile, string expectedUser) in expectedUsers)
        {
            string source = await File.ReadAllTextAsync(Path.Combine(root, dockerfile));
            string? effectiveUser = EffectiveFinalStageUser(source);
            await Assert.That(effectiveUser).IsEqualTo(expectedUser);
            await Assert.That(IsRootUser(effectiveUser)).IsFalse();
        }

        string api = await File.ReadAllTextAsync(Path.Combine(root, ProductionDockerfiles[0]));
        string blazor = await File.ReadAllTextAsync(Path.Combine(root, ProductionDockerfiles[1]));
        string migration = await File.ReadAllTextAsync(Path.Combine(root, ApplicationDockerfiles[2]));
        string provisioner = await File.ReadAllTextAsync(Path.Combine(root, ProductionDockerfiles[3]));
        string validation = await File.ReadAllTextAsync(Path.Combine(root, ProductionDockerfiles[4]));

        await Assert.That(api).Contains("HEALTHCHECK");
        await Assert.That(blazor).Contains("HEALTHCHECK");
        await Assert.That(migration).Contains("/var/lib/event-control-plane/data-protection-keys");
        await Assert.That(migration).Contains("/var/lib/event-control-plane/credentials");
        await Assert.That(migration).Contains("chown -R \"$APP_UID:$APP_UID\" /var/lib/event-control-plane");
        await Assert.That(migration).DoesNotContain("HEALTHCHECK");
        await Assert.That(provisioner).DoesNotContain("HEALTHCHECK");
        await Assert.That(validation).DoesNotContain("HEALTHCHECK");
    }

    [Test]
    public async Task EffectiveUserGuard_RejectsRootAppendedToTheFinalStage()
    {
        string root = FindRepositoryRoot();
        foreach (string dockerfile in ProductionDockerfiles)
        {
            string source = await File.ReadAllTextAsync(Path.Combine(root, dockerfile));
            await Assert.That(IsRootUser(EffectiveFinalStageUser($"{source}\nUSER root\n"))).IsTrue();
            await Assert.That(IsRootUser(EffectiveFinalStageUser($"{source}\nUSER 0:0\n"))).IsTrue();
        }
    }

    [Test]
    public async Task MandatoryChecker_RemotelyVerifiesEveryPinnedRegistryDigest()
    {
        string root = FindRepositoryRoot();
        string checker = await File.ReadAllTextAsync(
            Path.Combine(root, "scripts/check-mandatory-dependency-versions.sh"));

        foreach (string path in new[]
                 {
                     ".components.dotnet.sdkImage",
                     ".components.dotnet.runtimeImage",
                     ".components.postgresql.image",
                     ".components.keycloak.image",
                     ".components.cerbos.serverImage",
                     ".components.svix.serverImage",
                     ".releaseImages.productionValidationBase",
                 })
        {
            await Assert.That(checker).Contains(path);
        }

        await Assert.That(checker).Contains("docker buildx imagetools inspect");
        await Assert.That(checker).Contains(".Manifest.Digest");
        await Assert.That(checker).Contains("linux/amd64=");
    }

    [Test]
    public async Task GeneratorConfigurations_AreExcludedFromRuntimePublishOutputs()
    {
        string root = FindRepositoryRoot();
        foreach (string project in new[]
                 {
                     "src/Event.ControlPlane.Blazor/Event.ControlPlane.Blazor.csproj",
                     "src/Event.ControlPlane.Client/Event.ControlPlane.Client.csproj",
                 })
        {
            XElement item = XDocument.Load(Path.Combine(root, project))
                .Descendants("Content")
                .Single(element => element.Attribute("Update")?.Value == "nswag.json");
            await Assert.That(item.Attribute("CopyToOutputDirectory")?.Value).IsEqualTo("Never");
            await Assert.That(item.Attribute("CopyToPublishDirectory")?.Value).IsEqualTo("Never");
        }
    }

    [Test]
    public async Task BlazorRestoreGraph_RequiresFrameworkAssetsWithoutSourceInputs()
    {
        string root = FindRepositoryRoot();
        XElement project = XDocument.Load(
                Path.Combine(root, "src/Event.ControlPlane.Blazor/Event.ControlPlane.Blazor.csproj"))
            .Root!;
        using JsonDocument lockFile = JsonDocument.Parse(await File.ReadAllTextAsync(
            Path.Combine(root, "src/Event.ControlPlane.Blazor/packages.lock.json")));

        await Assert.That(project.Descendants("RequiresAspNetWebAssets").Single().Value).IsEqualTo("true");
        await Assert.That(lockFile.RootElement
            .GetProperty("dependencies")
            .GetProperty("net10.0")
            .TryGetProperty("Microsoft.AspNetCore.App.Internal.Assets", out _)).IsTrue();
    }

    [Test]
    public async Task ReleaseGuide_ContainsExactFiveImageRuntimeProofAndBoundedCleanup()
    {
        string root = FindRepositoryRoot();
        string guide = await File.ReadAllTextAsync(Path.Combine(root, "docs/PRODUCTION_OPERATIONS.md"));

        foreach (string dockerfile in ProductionDockerfiles)
        {
            await Assert.That(guide).Contains($"--file {dockerfile}");
        }

        foreach (string command in new[]
                 {
                     "--pull --no-cache",
                     "docker image inspect",
                     "--read-only",
                     "docker volume create",
                     "touch /var/lib/event-control-plane/data-protection-keys/.write-probe",
                     "up --detach --no-build --wait --wait-timeout 300",
                     "{{.State.Health.Status}}",
                     "down --volumes --remove-orphans",
                     "docker image rm \"${images[@]}\"",
                 })
        {
            await Assert.That(guide).Contains(command);
        }

        await Assert.That(guide).DoesNotContain("docker system prune");
        await Assert.That(guide).DoesNotContain("docker volume prune");
    }

    private static IReadOnlySet<string> ProjectReferenceClosure(string root, string rootProject)
    {
        var closure = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>();
        pending.Push(rootProject);

        while (pending.TryPop(out string? project))
        {
            if (!closure.Add(project))
            {
                continue;
            }

            string absoluteProject = Path.Combine(root, project);
            foreach (XElement reference in XDocument.Load(absoluteProject).Descendants("ProjectReference"))
            {
                string include = reference.Attribute("Include")?.Value
                    ?? throw new InvalidOperationException($"ProjectReference without Include in {project}.");
                include = include.Replace('\\', Path.DirectorySeparatorChar);
                string referenced = Path.GetRelativePath(
                        root,
                        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(absoluteProject)!, include)))
                    .Replace('\\', '/');
                pending.Push(referenced);
            }
        }

        return closure;
    }

    private static string? EffectiveFinalStageUser(string source)
    {
        var stageUsers = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        string? currentStage = null;
        string? currentUser = null;
        int unnamedStage = 0;

        foreach (string line in source.Split('\n').Select(value => value.Trim()))
        {
            if (line.StartsWith("FROM ", StringComparison.OrdinalIgnoreCase))
            {
                if (currentStage is not null)
                {
                    stageUsers[currentStage] = currentUser;
                }

                string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                currentUser = stageUsers.GetValueOrDefault(parts[1]);
                int aliasIndex = Array.FindIndex(parts, value => value.Equals("AS", StringComparison.OrdinalIgnoreCase));
                currentStage = aliasIndex >= 0 ? parts[aliasIndex + 1] : $"stage-{unnamedStage++}";
            }
            else if (line.StartsWith("USER ", StringComparison.OrdinalIgnoreCase))
            {
                currentUser = line[5..].Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
            }
        }

        return currentUser;
    }

    private static bool IsRootUser(string? user)
    {
        string principal = user?.Split(':', 2)[0] ?? string.Empty;
        return principal.Length == 0
            || principal.Equals("root", StringComparison.OrdinalIgnoreCase)
            || principal == "0";
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Event.ControlPlane.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root was not found.");
    }
}
