// ABOUTME: Guards managed and external production topology definitions for mandatory dependencies.
// ABOUTME: Requires identical runtime contracts, private management ports, and hardened provider artifacts.

using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Event.ControlPlane.Architecture.Tests;

public sealed class ProductionTopologyTests
{
    [Test]
    public async Task ResolvedProductionCompose_RejectsYamlNumericCoercionOfCerbosBundleVersion()
    {
        string root = FindRepositoryRoot();
        string resolvedCompose = await ResolveProductionComposeAsync(root);

        using JsonDocument document = JsonDocument.Parse(resolvedCompose);
        JsonElement environment = document.RootElement
            .GetProperty("services")
            .GetProperty("control-plane-api")
            .GetProperty("environment");

        await Assert.That(environment.GetProperty("Cerbos__PolicyBundleVersion").GetString())
            .IsEqualTo("20260715_1");
    }

    [Test]
    public async Task ManagedAndExternalTopologies_UseOneHardenedRuntimeContract()
    {
        string root = FindRepositoryRoot();
        string blueprintPath = Path.Combine(root, "deploy/coolify/control-plane-topologies.json");
        string compose = await File.ReadAllTextAsync(Path.Combine(root, "compose.production.yaml"));
        await Assert.That(File.Exists(blueprintPath)).IsTrue();

        using JsonDocument document = JsonDocument.Parse(await File.ReadAllTextAsync(blueprintPath));
        JsonElement rootElement = document.RootElement;
        await Assert.That(rootElement.GetProperty("schemaVersion").GetInt32()).IsEqualTo(1);

        JsonElement contracts = rootElement.GetProperty("runtimeContracts");
        string contractId = contracts.GetProperty("id").GetString()!;
        await Assert.That(contractId).IsEqualTo("mandatory-v1");

        string[] requiredProviders = ["postgresql", "keycloak", "cerbos", "svix", "coolify"];
        JsonElement topologies = rootElement.GetProperty("topologies");
        foreach (string topologyName in new[] { "managed", "external" })
        {
            JsonElement topology = topologies.GetProperty(topologyName);
            await Assert.That(topology.GetProperty("runtimeContract").GetString()).IsEqualTo(contractId);
            JsonElement providers = topology.GetProperty("providers");
            foreach (string provider in requiredProviders)
            {
                await Assert.That(providers.TryGetProperty(provider, out _)).IsTrue();
            }

            await Assert.That(providers.GetProperty("coolify").GetString()).IsEqualTo("external");
        }

        JsonElement artifacts = rootElement.GetProperty("artifacts");
        await Assert.That(artifacts.GetProperty("postgresql").GetString()).StartsWith("postgres:18-alpine@sha256:");
        await Assert.That(artifacts.GetProperty("keycloak").GetString()).StartsWith("quay.io/keycloak/keycloak:26.5.2@sha256:");
        await Assert.That(artifacts.GetProperty("cerbosBundleVersion").GetString()).IsEqualTo("20260715_1");
        await Assert.That(artifacts.GetProperty("cerbos").GetString()).StartsWith("ghcr.io/cerbos/cerbos@sha256:");
        await Assert.That(artifacts.GetProperty("svix").GetString()).StartsWith("svix/svix-server@sha256:");

        string[] publicEndpoints = rootElement.GetProperty("network").GetProperty("publicEndpoints")
            .EnumerateArray().Select(value => value.GetString()!).ToArray();
        await Assert.That(publicEndpoints).IsEquivalentTo(["control-plane-api:8080", "control-plane-blazor:8080"]);

        string[] privateEndpoints = rootElement.GetProperty("network").GetProperty("privateEndpoints")
            .EnumerateArray().Select(value => value.GetString()!).ToArray();
        foreach (string endpoint in new[]
        {
            "control-plane-api:9090", "postgresql:5432", "keycloak:8080",
            "cerbos:3592", "cerbos:3593", "svix:8071"
        })
        {
            await Assert.That(privateEndpoints).Contains(endpoint);
            await Assert.That(publicEndpoints).DoesNotContain(endpoint);
        }

        string[] hardening = rootElement.GetProperty("hardening")
            .EnumerateArray().Select(value => value.GetString()!).ToArray();
        await Assert.That(hardening).IsEquivalentTo(["non-root", "read-only", "cap-drop-all", "no-new-privileges"]);

        await Assert.That(compose).Contains("deploy/coolify/control-plane-topologies.json#mandatory-v1");
        await Assert.That(compose).Contains("control-plane-api:");
        await Assert.That(compose).Contains("control-plane-blazor:");
        await Assert.That(compose).Contains("control-plane-migrationservice:");
        await Assert.That(compose).Contains("cerbos-authorization:");
        await Assert.That(HasAbsoluteCerbosHealthcheck(compose)).IsTrue();
        await Assert.That(HasAbsoluteCerbosHealthcheck(
            compose.Replace("        - /cerbos\n        - healthcheck", "        - cerbos\n        - healthcheck", StringComparison.Ordinal)))
            .IsFalse();
        await Assert.That(compose).DoesNotContain("ports:");
        await Assert.That(compose).Contains("read_only: true");
        await Assert.That(compose).Contains("- ALL");
        await Assert.That(compose).Contains("no-new-privileges:true");

        string source = await File.ReadAllTextAsync(blueprintPath) + compose;
        await Assert.That(Regex.IsMatch(
            source,
            "provider(mode|selector)|implementation(mode|selector)|fallbackProvider",
            RegexOptions.IgnoreCase)).IsFalse();
    }

    private static bool HasAbsoluteCerbosHealthcheck(string compose)
    {
        return compose.Contains("        - /cerbos\n        - healthcheck", StringComparison.Ordinal)
            && !compose.Contains("        - cerbos\n        - healthcheck", StringComparison.Ordinal);
    }

    private static async Task<string> ResolveProductionComposeAsync(string root)
    {
        var startInfo = new ProcessStartInfo("docker")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add("compose");
        startInfo.ArgumentList.Add("--file");
        startInfo.ArgumentList.Add(Path.Combine(root, "compose.production.yaml"));
        startInfo.ArgumentList.Add("config");
        startInfo.ArgumentList.Add("--format");
        startInfo.ArgumentList.Add("json");

        foreach (string variable in new[]
                 {
                     "CONTROL_PLANE_API_HOST",
                     "CONTROL_PLANE_API_PUBLIC_URL",
                     "CONTROL_PLANE_BLAZOR_HOST",
                     "CONTROL_PLANE_BLAZOR_PUBLIC_URL",
                     "CONTROL_PLANE_DEPLOYMENT_SECRETS_FILE",
                     "CONTROL_PLANE_INITIALIZATION_SECRET",
                     "CONTROL_PLANE_OIDC_AUTHORITY",
                     "CONTROL_PLANE_PARTNER_DISPLAY_NAME",
                     "CONTROL_PLANE_POSTGRES_PASSWORD",
                     "CONTROL_PLANE_TRUSTED_PROXY_NETWORK",
                     "KEYCLOAK_ADMIN_CLIENT_ID",
                     "KEYCLOAK_ADMIN_CLIENT_SECRET",
                     "KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET",
                     "KEYCLOAK_CONTROL_PLANE_PARTNER_ACCOUNT_ID",
                     "KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_SECRET",
                     "KEYCLOAK_INTERNAL_URL",
                     "SVIX_AUTH_TOKEN",
                     "SVIX_ENDPOINT",
                 })
        {
            startInfo.Environment[variable] = "architecture-test";
        }

        using Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Docker Compose configuration process did not start.");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await process.WaitForExitAsync(timeout.Token);
        string output = await stdout;
        string error = await stderr;
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"Docker Compose configuration failed: {error}");
        }

        return output;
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
