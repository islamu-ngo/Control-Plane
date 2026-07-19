// ABOUTME: Locks the immutable Cerbos image, policy bundle version, and deployment ordering.
// ABOUTME: Prevents unvalidated, writable, mismatched, or runtime-editable policy activation.

using System.Text.RegularExpressions;

namespace Event.ControlPlane.Architecture.Tests;

public sealed class CerbosDeploymentConfigurationTests
{
    private const string CerbosImage =
        "ghcr.io/cerbos/cerbos@sha256:c3fe64202e3793b7e9c41c5cbfcf390a51fb28ebce0a7d70754155e70db839c4";
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    [Test]
    public async Task PolicyBundle_IsVersionedPinnedReadOnlyAndValidatedBeforeActivation()
    {
        string version = (await File.ReadAllTextAsync(PathInRepository(
            "policies/cerbos/BUNDLE_VERSION"))).Trim();
        string configuration = await File.ReadAllTextAsync(PathInRepository(
            "docker/cerbos/cerbos.yaml"));
        string compose = await File.ReadAllTextAsync(PathInRepository("compose.production.yaml"));
        string appHost = await File.ReadAllTextAsync(PathInRepository(
            "src/Event.ControlPlane.AppHost/Program.cs"));
        string validation = await File.ReadAllTextAsync(PathInRepository(
            "scripts/check-cerbos-policies.sh"));
        string health = await File.ReadAllTextAsync(PathInRepository(
            "src/Event.ControlPlane.ServiceDefaults/ControlPlaneServiceDefaultsExtensions.cs"));
        var violations = new List<string>();

        if (!Regex.IsMatch(version, @"^[0-9]{8}_[0-9]+$", RegexOptions.CultureInvariant))
        {
            violations.Add("bundle version is not release-correlated");
        }

        foreach (string policy in Directory.GetFiles(
                     PathInRepository("policies/cerbos/resource_policies"),
                     "*.yaml"))
        {
            string source = await File.ReadAllTextAsync(policy);
            if (!source.Contains($"version: \"{version}\"", StringComparison.Ordinal))
            {
                violations.Add($"policy version mismatch: {Path.GetFileName(policy)}");
            }
        }

        Require(configuration, $"defaultPolicyVersion: \"{version}\"", "Cerbos default policy version", violations);
        Require(configuration, "directory: /policies", "Cerbos disk policy directory", violations);
        Require(configuration, "watchForChanges: false", "immutable disk policy store", violations);
        Require(validation, CerbosImage, "validation image digest", violations);

        Require(compose, "cerbos-policy-validation:", "Compose policy validation job", violations);
        Require(compose, "cerbos-authorization:", "Compose Cerbos service", violations);
        Require(compose, $"image: {CerbosImage}", "Compose image digest", violations);
        Require(compose, "./policies/cerbos:/policies:ro", "Compose read-only policy mount", violations);
        Require(compose, "./docker/cerbos/cerbos.yaml:/config/cerbos.yaml:ro", "Compose read-only config mount", violations);
        Require(compose, "Cerbos__Endpoint: http://cerbos-authorization:3593", "Compose API endpoint", violations);
        Require(compose, $"Cerbos__PolicyBundleVersion: \"{version}\"", "Compose expected bundle version", violations);
        Require(compose, "cerbos-policy-validation:\n        condition: service_completed_successfully", "validation-before-Cerbos ordering", violations);
        Require(compose, "cerbos-authorization:\n        condition: service_healthy", "Cerbos-before-API ordering", violations);

        Require(appHost, "AddContainer(\"cerbos-policy-validation\"", "AppHost policy validation job", violations);
        Require(appHost, "AddContainer(\"cerbos-authorization\"", "AppHost Cerbos service", violations);
        Require(appHost, CerbosImage, "AppHost image digest", violations);
        Require(appHost, "isReadOnly: true", "AppHost read-only mounts", violations);
        Require(appHost, $"const string CerbosPolicyBundleVersion = \"{version}\";", "AppHost bundle version", violations);
        Require(appHost, "\"Cerbos__PolicyBundleVersion\", CerbosPolicyBundleVersion", "AppHost expected bundle version", violations);
        Require(appHost, ".WaitForCompletion(cerbosPolicyValidation)", "AppHost validation-before-Cerbos ordering", violations);
        Require(appHost, ".WaitFor(cerbos)", "AppHost Cerbos-before-API ordering", violations);

        Require(health, "expectedPolicyBundleVersion", "readiness expected bundle version", violations);
        Require(health, "loadedPolicyBundleVersion", "readiness loaded bundle version", violations);

        await Assert.That(string.Join(Environment.NewLine, violations)).IsEqualTo(string.Empty);
    }

    private static void Require(
        string source,
        string expected,
        string description,
        ICollection<string> violations)
    {
        if (!source.Contains(expected, StringComparison.Ordinal))
        {
            violations.Add(description);
        }
    }

    private static string PathInRepository(string relativePath) =>
        Path.Combine(RepositoryRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "Event.ControlPlane.slnx")))
        {
            current = current.Parent;
        }

        return current?.FullName
            ?? throw new InvalidOperationException("Could not locate the repository root.");
    }
}
