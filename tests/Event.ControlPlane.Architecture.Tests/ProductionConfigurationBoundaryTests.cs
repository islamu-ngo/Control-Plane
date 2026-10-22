// ABOUTME: Executes the networkless production validator against safe and hostile host/proxy inputs.
// ABOUTME: Locks the Compose-secret and runtime fail-fast boundary without retaining secret values.

using System.Diagnostics;
using System.Runtime.Versioning;
using Event.ControlPlane.ServiceDefaults;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace Event.ControlPlane.Architecture.Tests;

[SupportedOSPlatform("linux")]
public sealed class ProductionConfigurationBoundaryTests
{
    // The production parent-owner invariant needs Linux's root-owned sticky directory.
    private const string SecretFixtureDirectory = "/tmp";

    [Test]
    public async Task ProductionValidator_AcceptsExactHostsPrivateNetworksAndReadableSecretFile()
    {
        string secretFile = await CreateDeploymentSecretsFileAsync();
        try
        {
            var result = await RunValidatorAsync(secretFile);

            await Assert.That(result.ExitCode).IsEqualTo(0);
            await Assert.That(result.Output).DoesNotContain("database-password-canary");
        }
        finally
        {
            File.Delete(secretFile);
        }
    }

    [Test]
    public async Task ProductionValidator_RejectsDeploymentSecretFileWithWrongSourceMode()
    {
        string secretFile = await CreateDeploymentSecretsFileAsync(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        try
        {
            var result = await RunValidatorAsync(secretFile);

            await Assert.That(result.ExitCode).IsNotEqualTo(0);
            await Assert.That(result.Output).Contains("mode 0440");
            await Assert.That(result.Output).DoesNotContain("database-password-canary");
        }
        finally
        {
            File.SetUnixFileMode(secretFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.Delete(secretFile);
        }
    }

    [Test]
    public async Task ProductionValidator_RejectsDeploymentSecretFileWithWrongSourceOwner()
    {
        string secretFile = await CreateDeploymentSecretsFileAsync();
        try
        {
            var result = await RunValidatorAsync(secretFile, normalizeSecretOwner: false);

            await Assert.That(result.ExitCode).IsNotEqualTo(0);
            await Assert.That(result.Output).Contains("owned by UID 1654 and GID 65532");
            await Assert.That(result.Output).DoesNotContain("database-password-canary");
        }
        finally
        {
            File.Delete(secretFile);
        }
    }

    [Test]
    public async Task ProductionValidator_RejectsSymbolicLinkDeploymentSecretSource()
    {
        string target = await CreateDeploymentSecretsFileAsync();
        string link = Path.Combine(
            SecretFixtureDirectory,
            $"control-plane-deployment-secrets-link-{Guid.NewGuid():N}.json");
        File.CreateSymbolicLink(link, target);
        try
        {
            var result = await RunValidatorAsync(link);

            await Assert.That(result.ExitCode).IsNotEqualTo(0);
            await Assert.That(result.Output).Contains("symbolic link");
            await Assert.That(result.Output).DoesNotContain(link);
            await Assert.That(result.Output).DoesNotContain("database-password-canary");
        }
        finally
        {
            File.Delete(link);
            File.Delete(target);
        }
    }

    [Test]
    public async Task ProductionValidator_RejectsDeploymentSecretInUnprotectedParent()
    {
        string directory = Path.Combine(
            SecretFixtureDirectory,
            $"control-plane-unprotected-secrets-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        File.SetUnixFileMode(
            directory,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
            | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute);
        string path = Path.Combine(directory, "deployment-secrets.json");
        await File.WriteAllTextAsync(
            path,
            "{\"DeploymentSecrets\":{\"database\":{\"primary\":{\"value\":\"fixture\"}}}}");
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.GroupRead);
        try
        {
            var result = await RunValidatorAsync(path);

            await Assert.That(result.ExitCode).IsNotEqualTo(0);
            await Assert.That(result.Output).Contains("protected parent directory");
            await Assert.That(result.Output).DoesNotContain(path);
        }
        finally
        {
            File.Delete(path);
            Directory.Delete(directory);
        }
    }

    [Test]
    public async Task ProductionValidator_RejectsSymlinkedParentChain()
    {
        string target = await CreateDeploymentSecretsFileAsync();
        string parentLink = Path.Combine(
            SecretFixtureDirectory,
            $"control-plane-parent-link-{Guid.NewGuid():N}");
        Directory.CreateSymbolicLink(parentLink, SecretFixtureDirectory);
        string linkedPath = Path.Combine(parentLink, ".", Path.GetFileName(target));
        try
        {
            var result = await RunValidatorAsync(linkedPath);

            await Assert.That(result.ExitCode).IsNotEqualTo(0);
            await Assert.That(result.Output).Contains("non-symlink protected parent directory");
            await Assert.That(result.Output).DoesNotContain(linkedPath);
        }
        finally
        {
            Directory.Delete(parentLink);
            File.Delete(target);
        }
    }

    [Arguments("127.0.0.1/32")]
    [Arguments("10.20.0.0/16")]
    [Arguments("192.168.1.0/24")]
    [Arguments("fd00::/64")]
    [Arguments("::1/128")]
    [Test]
    public async Task ProductionValidator_AcceptsBoundedPrivateAndLoopbackNetworks(string network)
    {
        string secretFile = await CreateDeploymentSecretsFileAsync();
        try
        {
            var result = await RunValidatorAsync(
                secretFile,
                "CONTROL_PLANE_TRUSTED_PROXY_NETWORK",
                network);

            await Assert.That(result.ExitCode).IsEqualTo(0);
        }
        finally
        {
            File.Delete(secretFile);
        }
    }

    [Arguments("CONTROL_PLANE_API_HOST", "*")]
    [Arguments("CONTROL_PLANE_API_HOST", "https://api.control-plane.invalid")]
    [Arguments("CONTROL_PLANE_API_HOST", "api.control-plane.invalid:443")]
    [Arguments("CONTROL_PLANE_API_HOST", "bad host")]
    [Arguments("CONTROL_PLANE_API_HOST", "127.0.0.1")]
    [Arguments("CONTROL_PLANE_BLAZOR_HOST", "10.20.30.40")]
    [Arguments("CONTROL_PLANE_TRUSTED_PROXY_NETWORK", "0.0.0.0/0")]
    [Arguments("CONTROL_PLANE_TRUSTED_PROXY_NETWORK", "::/0")]
    [Arguments("CONTROL_PLANE_TRUSTED_PROXY_NETWORK", "8.8.8.0/24")]
    [Arguments("CONTROL_PLANE_TRUSTED_PROXY_NETWORK", "10.0.0.0/8")]
    [Arguments("CONTROL_PLANE_TRUSTED_PROXY_NETWORK", "fd00::/48")]
    [Arguments("CONTROL_PLANE_TRUSTED_PROXY_NETWORK", "not-a-network")]
    [Test]
    public async Task ProductionValidator_RejectsUnsafeHostAndProxyInputs(string key, string value)
    {
        string secretFile = await CreateDeploymentSecretsFileAsync();
        try
        {
            var result = await RunValidatorAsync(secretFile, key, value);

            await Assert.That(result.ExitCode).IsNotEqualTo(0);
            await Assert.That(result.Output).DoesNotContain("database-password-canary");
        }
        finally
        {
            File.Delete(secretFile);
        }
    }

    [Arguments("10.20.30.40")]
    [Arguments("999.999.999.999")]
    [Arguments("12345")]
    [Test]
    public async Task ProductionValidator_RejectsNumericHostWhenPublicUrlMatches(string numericHost)
    {
        string secretFile = await CreateDeploymentSecretsFileAsync();
        try
        {
            var result = await RunValidatorAsync(
                secretFile,
                "CONTROL_PLANE_API_HOST",
                numericHost,
                "CONTROL_PLANE_API_PUBLIC_URL",
                $"https://{numericHost}");

            await Assert.That(result.ExitCode).IsNotEqualTo(0);
            await Assert.That(result.Output).Contains("exact DNS host");
        }
        finally
        {
            File.Delete(secretFile);
        }
    }

    [Arguments("10.1/16")]
    [Arguments("167772160/16")]
    [Arguments("0x0A000000/16")]
    [Arguments("012.0.0.0/16")]
    [Arguments("10.0.0.1/16")]
    [Arguments("10.0.0.0/016")]
    [Test]
    public async Task ProductionValidator_RejectsNonCanonicalIpv4Networks(string network)
    {
        string secretFile = await CreateDeploymentSecretsFileAsync();
        try
        {
            var result = await RunValidatorAsync(
                secretFile,
                "CONTROL_PLANE_TRUSTED_PROXY_NETWORK",
                network);

            await Assert.That(result.ExitCode).IsNotEqualTo(0);
        }
        finally
        {
            File.Delete(secretFile);
        }
    }

    [Test]
    public async Task ProductionCompose_UsesHostEnforcedDeploymentSecretOwnership()
    {
        string root = FindRepositoryRoot();
        string compose = await File.ReadAllTextAsync(Path.Combine(root, "compose.production.yaml"));
        string validatorDockerfile = await File.ReadAllTextAsync(Path.Combine(
            root,
            "docker",
            "production-validation",
            "Dockerfile"));
        string validator = await File.ReadAllTextAsync(Path.Combine(
            root,
            "docker",
            "production-validation",
            "validate-production-environment.sh"));

        await Assert.That(compose).Contains("control-plane-deployment-secrets:");
        await Assert.That(compose).Contains("CONTROL_PLANE_DEPLOYMENT_SECRETS_FILE");
        await Assert.That(compose).Contains("DeploymentSecrets__File: /run/secrets/control-plane-deployment-secrets.json");
        await Assert.That(compose).Contains("target: control-plane-deployment-secrets.json");
        await Assert.That(compose).DoesNotContain("\n        uid:");
        await Assert.That(compose).DoesNotContain("\n        gid:");
        await Assert.That(compose).DoesNotContain("\n        mode:");
        await Assert.That(validatorDockerfile).Contains("USER 65532:65532");
        await Assert.That(validator).Contains("stat -c '%u:%g:%a'");
        await Assert.That(validator).Contains("1654:65532:440");
        await Assert.That(validator).Contains("stat -c '%u:%g:%a' \"$value\" 2>/dev/null");
        await Assert.That(validator).Contains("wc -c 2>/dev/null < \"$value\"");
    }

    [Test]
    public async Task ProductionRunbook_SecretRotationCreatesPrivateCandidateAndRecreatesConsumers()
    {
        string runbook = await File.ReadAllTextAsync(Path.Combine(
            FindRepositoryRoot(),
            "docs",
            "PRODUCTION_OPERATIONS.md"));
        int sectionStart = runbook.IndexOf(
            "Prepare a newly written source before Compose can observe it",
            StringComparison.Ordinal);
        int sectionEnd = runbook.IndexOf(
            "## Production artifacts",
            sectionStart,
            StringComparison.Ordinal);
        await Assert.That(sectionStart).IsGreaterThanOrEqualTo(0);
        await Assert.That(sectionEnd).IsGreaterThan(sectionStart);

        string rotation = runbook[sectionStart..sectionEnd];
        int candidate = rotation.IndexOf(
            "deployment_secret_candidate=",
            StringComparison.Ordinal);
        int create = rotation.IndexOf(
            "sudo sh -c 'umask 077; set -C; : > \"$1\"' sh \"$deployment_secret_candidate\"",
            StringComparison.Ordinal);

        await Assert.That(create).IsGreaterThan(candidate);
        await Assert.That(rotation).Contains("test ! -L \"$deployment_secret_parent\"");
        await Assert.That(rotation).Contains("realpath -e -- \"$deployment_secret_parent\"");
        await Assert.That(rotation).Contains("test ! -L \"$deployment_secret_candidate\"");
        await Assert.That(rotation).Contains("test ! -L \"$CONTROL_PLANE_DEPLOYMENT_SECRETS_FILE\"");
        await Assert.That(rotation).Contains("protected root-owned directory");
        await Assert.That(rotation).Contains(
            "\"${compose[@]}\" run --rm --no-deps production-environment-validation");
        await Assert.That(rotation).Contains(
            "\"${compose[@]}\" up --detach --wait --force-recreate control-plane-api");
        await Assert.That(rotation).DoesNotContain("\"${compose[@]}\" restart");
    }

    [Test]
    public async Task RuntimeProductionBoundary_AcceptsOnlyExactHostsAndPrivateTrustInputs()
    {
        var valid = RuntimeConfiguration();
        ControlPlaneProductionConfiguration.ValidateProxyBoundary(valid, ProductionEnvironment.Instance);

        IConfiguration[] invalidConfigurations =
        [
            RuntimeConfiguration(("AllowedHosts", "*")),
            RuntimeConfiguration(("AllowedHosts", "api.control-plane.invalid;;control-plane-api")),
            RuntimeConfiguration(("AllowedHosts", "api.control-plane.invalid;api.control-plane.invalid")),
            RuntimeConfiguration(("AllowedHosts", "127.0.0.1;control-plane-api")),
            RuntimeConfiguration(("ForwardedHeaders:AllowedHosts:0", "10.20.30.40")),
            RuntimeConfiguration(
                ("AllowedHosts", "999.999.999.999;control-plane-api"),
                ("ForwardedHeaders:AllowedHosts:0", "999.999.999.999")),
            RuntimeConfiguration(
                ("AllowedHosts", "12345;control-plane-api"),
                ("ForwardedHeaders:AllowedHosts:0", "12345")),
            RuntimeConfiguration(("ForwardedHeaders:AllowedHosts:0", "https://api.control-plane.invalid")),
            RuntimeConfiguration(("ForwardedHeaders:KnownNetworks:0", "0.0.0.0/0")),
            RuntimeConfiguration(("ForwardedHeaders:KnownNetworks:0", "10.0.0.0/8")),
            RuntimeConfiguration(("ForwardedHeaders:KnownNetworks:0", "fd00::/48")),
            RuntimeConfiguration(("ForwardedHeaders:KnownProxies:0", "8.8.8.8")),
            RuntimeConfiguration(
                ("ForwardedHeaders:KnownNetworks:1", "172.20.0.0/16"))
        ];

        foreach (var invalid in invalidConfigurations)
        {
            await Assert.That(() => ControlPlaneProductionConfiguration.ValidateProxyBoundary(
                    invalid,
                    ProductionEnvironment.Instance))
                .Throws<InvalidOperationException>();
        }
    }

    [Arguments("::ffff:10.0.0.0/112")]
    [Arguments("::ffff:a00:0/112")]
    [Arguments("::ffff:127.0.0.1/128")]
    [Test]
    public async Task RuntimeProductionBoundary_RejectsIpv4MappedIpv6Networks(string network)
    {
        IConfiguration configuration = RuntimeConfiguration(
            ("ForwardedHeaders:KnownNetworks:0", network));

        await Assert.That(() => ControlPlaneProductionConfiguration.ValidateProxyBoundary(
                configuration,
                ProductionEnvironment.Instance))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public void RuntimeProductionBoundary_AcceptsCanonicalPrivateIpv4Network()
    {
        IConfiguration configuration = RuntimeConfiguration(
            ("ForwardedHeaders:KnownNetworks:0", "10.20.0.0/16"));

        ControlPlaneProductionConfiguration.ValidateProxyBoundary(
            configuration,
            ProductionEnvironment.Instance);
    }

    [Arguments("10.1/16")]
    [Arguments("167772160/16")]
    [Arguments("0x0A000000/16")]
    [Arguments("012.0.0.0/16")]
    [Arguments("10.0.0.1/16")]
    [Arguments("10.0.0.0/016")]
    [Test]
    public async Task RuntimeProductionBoundary_RejectsNonCanonicalIpv4Networks(string network)
    {
        IConfiguration configuration = RuntimeConfiguration(
            ("ForwardedHeaders:KnownNetworks:0", network));

        await Assert.That(() => ControlPlaneProductionConfiguration.ValidateProxyBoundary(
                configuration,
                ProductionEnvironment.Instance))
            .Throws<InvalidOperationException>();
    }

    [Arguments("10.1")]
    [Arguments("167772160")]
    [Arguments("0x0A000000")]
    [Arguments("012.0.0.0")]
    [Test]
    public async Task RuntimeProductionBoundary_RejectsNonCanonicalIpv4Proxies(string proxy)
    {
        IConfiguration configuration = RuntimeConfiguration(
            ("ForwardedHeaders:KnownProxies:0", proxy));

        await Assert.That(() => ControlPlaneProductionConfiguration.ValidateProxyBoundary(
                configuration,
                ProductionEnvironment.Instance))
            .Throws<InvalidOperationException>();
    }

    [Arguments("10.0.0.0/16")]
    [Arguments("172.20.4.0/24")]
    [Arguments("192.168.10.8/29")]
    [Arguments("127.0.0.1/32")]
    [Test]
    public void RuntimeProductionBoundary_AcceptsCanonicalPrivateIpv4Networks(string network)
    {
        IConfiguration configuration = RuntimeConfiguration(
            ("ForwardedHeaders:KnownNetworks:0", network));

        ControlPlaneProductionConfiguration.ValidateProxyBoundary(
            configuration,
            ProductionEnvironment.Instance);
    }

    [Test]
    public void RuntimeProductionBoundary_AcceptsCanonicalPrivateIpv4Proxy()
    {
        IConfiguration configuration = RuntimeConfiguration(
            ("ForwardedHeaders:KnownProxies:0", "10.0.0.1"));

        ControlPlaneProductionConfiguration.ValidateProxyBoundary(
            configuration,
            ProductionEnvironment.Instance);
    }

    private static async Task<(int ExitCode, string Output)> RunValidatorAsync(
        string secretFile,
        string? overrideKey = null,
        string? overrideValue = null,
        string? additionalOverrideKey = null,
        string? additionalOverrideValue = null,
        bool normalizeSecretOwner = true)
    {
        string productionScript = Path.Combine(
            FindRepositoryRoot(),
            "docker",
            "production-validation",
            "validate-production-environment.sh");
        string ownerAndGroup = await ReadOwnerAndGroupAsync(secretFile);
        string script = Path.Combine(
            Path.GetTempPath(),
            $"control-plane-production-validator-{Guid.NewGuid():N}.sh");
        string source = await File.ReadAllTextAsync(productionScript);
        if (normalizeSecretOwner)
        {
            source = source.Replace(
                "expected_deployment_secret_metadata='1654:65532:440'",
                $"expected_deployment_secret_metadata='{ownerAndGroup}:440'",
                StringComparison.Ordinal);
        }
        await File.WriteAllTextAsync(script, source);

        var start = new ProcessStartInfo("/bin/sh", script)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false
        };
        foreach (var pair in ValidEnvironment(secretFile))
        {
            start.Environment[pair.Key] = pair.Value;
        }

        if (overrideKey is not null)
        {
            start.Environment[overrideKey] = overrideValue;
        }

        if (additionalOverrideKey is not null)
        {
            start.Environment[additionalOverrideKey] = additionalOverrideValue;
        }

        try
        {
            using var process = Process.Start(start)!;
            string standardOutput = await process.StandardOutput.ReadToEndAsync();
            string standardError = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            return (process.ExitCode, standardOutput + standardError);
        }
        finally
        {
            File.Delete(script);
        }
    }

    private static async Task<string> ReadOwnerAndGroupAsync(string path)
    {
        var start = new ProcessStartInfo("/usr/bin/stat")
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("%u:%g");
        start.ArgumentList.Add(path);

        using var process = Process.Start(start)!;
        string output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        return process.ExitCode == 0
            ? output.Trim()
            : throw new InvalidOperationException("Temporary deployment-secret metadata could not be read.");
    }

    private static IReadOnlyDictionary<string, string> ValidEnvironment(string secretFile) =>
        new Dictionary<string, string>
        {
            ["CONTROL_PLANE_API_PUBLIC_URL"] = "https://api.control-plane.invalid",
            ["CONTROL_PLANE_API_HOST"] = "api.control-plane.invalid",
            ["CONTROL_PLANE_BLAZOR_PUBLIC_URL"] = "https://control-plane.invalid",
            ["CONTROL_PLANE_BLAZOR_HOST"] = "control-plane.invalid",
            ["CONTROL_PLANE_OIDC_AUTHORITY"] = "https://identity.control-plane.invalid/realms/ISLAMU-Control-Plane-Admin",
            ["CONTROL_PLANE_TRUSTED_PROXY_NETWORK"] = "172.20.0.0/16",
            ["CONTROL_PLANE_DEPLOYMENT_SECRETS_FILE"] = secretFile,
            ["CONTROL_PLANE_POSTGRES_PASSWORD"] = "postgres-password-0001",
            ["KEYCLOAK_ADMIN_CLIENT_SECRET"] = "keycloak-admin-secret-0002",
            ["KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET"] = "keycloak-blazor-secret-0003",
            ["KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_SECRET"] = "keycloak-partner-secret-0004",
            ["CONTROL_PLANE_INITIALIZATION_SECRET"] = "initialization-secret-0005",
            ["SVIX_AUTH_TOKEN"] = "svix-auth-token-0006",
            ["SVIX_ENDPOINT"] = "https://svix.control-plane.invalid",
            ["KEYCLOAK_INTERNAL_URL"] = "https://identity-internal.control-plane.invalid",
            ["KEYCLOAK_REALM"] = "ISLAMU-Control-Plane-Admin",
            ["KEYCLOAK_CONTROL_PLANE_PARTNER_ACCOUNT_ID"] = "01990e90-4a80-7000-8000-000000000002",
            ["CONTROL_PLANE_PARTNER_DISPLAY_NAME"] = "Production Partner"
        };

    private static IConfiguration RuntimeConfiguration(params (string Key, string Value)[] overrides)
    {
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["AllowedHosts"] = "api.control-plane.invalid;control-plane-api",
            ["ForwardedHeaders:AllowedHosts:0"] = "api.control-plane.invalid",
            ["ForwardedHeaders:KnownNetworks:0"] = "172.20.0.0/16"
        };
        foreach (var (key, value) in overrides)
        {
            values[key] = value;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    private static async Task<string> CreateDeploymentSecretsFileAsync(
        UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.GroupRead)
    {
        string path = Path.Combine(SecretFixtureDirectory, $"control-plane-deployment-secrets-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(
            path,
            """
            {"DeploymentSecrets":{"database":{"primary":{"username":"event","password":"database-password-canary","database":"event"}}}}
            """);
        File.SetUnixFileMode(path, mode);
        return path;
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? current = new(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "Event.ControlPlane.slnx")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Repository root was not found.");
    }

    private sealed class ProductionEnvironment : IHostEnvironment
    {
        internal static ProductionEnvironment Instance { get; } = new();

        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "Event.ControlPlane.Architecture.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
