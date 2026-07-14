// ABOUTME: Locks the private Control Plane production realm default and local identity fixture parity.
// ABOUTME: Exercises networkless input validation and rejects stale BFF or realm-role mapper shapes.

using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Event.ControlPlane.Architecture.Tests;

public sealed class ProductionIdentityConfigurationTests
{
    private const string DedicatedRealm = "ISLAMU-Control-Plane-Admin";
    private const string BffClientId = "islamu-event-control-plane";
    private const string ApiClientId = "event-control-plane-api";
    private const string PartnerClientId = "event-control-plane-partner-automation";
    private const string RolesScope = "control-plane.roles";
    private static readonly string RepositoryRoot = FindRepositoryRoot();
    private static readonly string[] DisposableSecrets =
    [
        "Db-A7r9kL2mN4pQ6sT8",
        "Admin-B8s0mN3pQ5rT7vX9",
        "Bff-C9t1nP4qR6sV8xZ0",
        "Partner-D0v2pQ5rT7wY9zB1"
    ];

    [Test]
    public async Task ProductionRealmDefault_IsDedicatedAndConsistent()
    {
        var violations = new List<string>();
        var environment = ReadEnvironmentExample();
        if (environment.GetValueOrDefault("KEYCLOAK_REALM") != DedicatedRealm)
        {
            violations.Add(".env.example KEYCLOAK_REALM");
        }

        if (environment.GetValueOrDefault("CONTROL_PLANE_OIDC_AUTHORITY")
            != $"https://identity.example/realms/{DedicatedRealm}")
        {
            violations.Add(".env.example CONTROL_PLANE_OIDC_AUTHORITY");
        }

        var compose = await File.ReadAllTextAsync(PathInRepository("compose.production.yaml"));
        var composeDefaults = Regex.Matches(
                compose,
                @"^\s+KEYCLOAK_REALM:\s+\$\{KEYCLOAK_REALM:-(?<realm>[A-Za-z0-9._-]+)\}\s*$",
                RegexOptions.Multiline | RegexOptions.CultureInvariant)
            .Select(match => match.Groups["realm"].Value)
            .ToArray();
        if (composeDefaults.Length != 2 || composeDefaults.Any(value => value != DedicatedRealm))
        {
            violations.Add("Compose KEYCLOAK_REALM consumers");
        }

        var provisioner = await File.ReadAllTextAsync(
            PathInRepository("docker/keycloak/provision-control-plane-client.sh"));
        var provisionerDefault = Regex.Match(
            provisioner,
            @"^KEYCLOAK_REALM=""\$\{KEYCLOAK_REALM:-(?<realm>[A-Za-z0-9._-]+)\}""$",
            RegexOptions.Multiline | RegexOptions.CultureInvariant);
        if (!provisionerDefault.Success
            || provisionerDefault.Groups["realm"].Value != DedicatedRealm)
        {
            violations.Add("provisioner KEYCLOAK_REALM default");
        }

        await Assert.That(string.Join(Environment.NewLine, violations)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task AppHostAndRealmFixture_MatchProductionIdentityContract()
    {
        var program = await File.ReadAllTextAsync(
            PathInRepository("src/Event.ControlPlane.AppHost/Program.cs"));
        var violations = CollectRealmParityViolations(
            PathInRepository("src/Event.ControlPlane.AppHost/Keycloak/event-control-plane-realm.json"));

        if (!program.Contains(
                $"const string KeycloakBlazorClientId = \"{BffClientId}\";",
                StringComparison.Ordinal))
        {
            violations.Add("AppHost BFF client ID is not canonical");
        }

        if (program.Contains("event-control-plane-blazor", StringComparison.Ordinal))
        {
            violations.Add("AppHost retains legacy BFF client ID");
        }

        await Assert.That(string.Join(Environment.NewLine, violations)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Provisioner_MissingRealmCheckIsReadOnlyAndActionable()
    {
        var source = await File.ReadAllTextAsync(
            PathInRepository("docker/keycloak/provision-control-plane-client.sh"));
        var mainIndex = source.IndexOf("main() {", StringComparison.Ordinal);
        var authenticateIndex = source.IndexOf("\n  authenticate\n", mainIndex, StringComparison.Ordinal);
        var realmReadIndex = source.IndexOf(
            "kc get \"realms/$KEYCLOAK_REALM\"",
            authenticateIndex,
            StringComparison.Ordinal);
        var firstMutationIndex = source.IndexOf(
            "\n  ensure_realm_role",
            realmReadIndex,
            StringComparison.Ordinal);
        var violations = new List<string>();

        if (authenticateIndex < 0
            || realmReadIndex <= authenticateIndex
            || firstMutationIndex <= realmReadIndex)
        {
            violations.Add("remote realm check is not after authentication and before mutation");
        }

        if (!source.Contains("must be created or restored explicitly", StringComparison.Ordinal)
            || !source.Contains("KEYCLOAK_REALM=ISLAMU", StringComparison.Ordinal)
            || !source.Contains("shared mode", StringComparison.Ordinal))
        {
            violations.Add("missing realm guidance is incomplete");
        }

        if (source.Contains("kc create realms", StringComparison.Ordinal))
        {
            violations.Add("provisioner must not create realms");
        }

        await Assert.That(string.Join(Environment.NewLine, violations)).IsEqualTo(string.Empty);
    }

    [Test]
    [Arguments(
        DedicatedRealm,
        "https://identity.ops.invalid/realms/ISLAMU-Control-Plane-Admin")]
    [Arguments(
        "ISLAMU",
        "https://identity.ops.invalid/realms/ISLAMU/")]
    public async Task ProductionValidator_AcceptsMatchingDedicatedOrExplicitSharedRealm(
        string realm,
        string authority)
    {
        var result = await RunValidatorAsync(realm, authority);

        await Assert.That(result.ExitCode).IsEqualTo(0);
        await Assert.That(result.CombinedOutput)
            .Contains("Production inputs passed structural validation.");
        await AssertSecretsAreAbsent(result.CombinedOutput);
    }

    [Test]
    [Arguments("", "https://identity.ops.invalid/realms/ISLAMU-Control-Plane-Admin", "KEYCLOAK_REALM")]
    [Arguments("bad realm", "https://identity.ops.invalid/realms/ISLAMU-Control-Plane-Admin", "KEYCLOAK_REALM")]
    [Arguments("ISLAMU/extra", "https://identity.ops.invalid/realms/ISLAMU-Control-Plane-Admin", "KEYCLOAK_REALM")]
    [Arguments(DedicatedRealm, "", "CONTROL_PLANE_OIDC_AUTHORITY")]
    [Arguments(DedicatedRealm, "https:///realms/ISLAMU-Control-Plane-Admin", "CONTROL_PLANE_OIDC_AUTHORITY")]
    [Arguments(DedicatedRealm, "https://operator:credential@identity.ops.invalid/realms/ISLAMU-Control-Plane-Admin", "CONTROL_PLANE_OIDC_AUTHORITY")]
    [Arguments(DedicatedRealm, "https://identity.ops.invalid/realms/ISLAMU-Control-Plane-Admin?mode=shared", "CONTROL_PLANE_OIDC_AUTHORITY")]
    [Arguments(DedicatedRealm, "https://identity.ops.invalid/realms/ISLAMU-Control-Plane-Admin#fragment", "CONTROL_PLANE_OIDC_AUTHORITY")]
    [Arguments(DedicatedRealm, "https://identity.ops.invalid/realms/ISLAMU-Control-Plane-Admin/extra", "CONTROL_PLANE_OIDC_AUTHORITY")]
    [Arguments(DedicatedRealm, "https://identity.ops.invalid/realms/islamu-control-plane-admin", "CONTROL_PLANE_OIDC_AUTHORITY")]
    [Arguments(DedicatedRealm, "https://identity.ops.invalid/realms/ISLAMU", "CONTROL_PLANE_OIDC_AUTHORITY")]
    [Arguments("ISLAMU", "https://identity.ops.invalid/realms/ISLAMU-Control-Plane-Admin", "CONTROL_PLANE_OIDC_AUTHORITY")]
    [Arguments(DedicatedRealm, "https://identity.ops.invalid/realms/ISLAMU-Control-Plane-Admin//", "CONTROL_PLANE_OIDC_AUTHORITY")]
    public async Task ProductionValidator_RejectsMalformedOrMismatchedRealmBeforeNetwork(
        string realm,
        string authority,
        string expectedVariable)
    {
        var result = await RunValidatorAsync(realm, authority);

        await Assert.That(result.ExitCode).IsNotEqualTo(0);
        await Assert.That(result.CombinedOutput).Contains(expectedVariable);
        await Assert.That(result.CombinedOutput.Length).IsLessThan(1024);
        await AssertSecretsAreAbsent(result.CombinedOutput);
    }

    [Test]
    public async Task RealmParityCheck_DetectsLegacyClientAndGenericRolesMapper()
    {
        var sourcePath = PathInRepository(
            "src/Event.ControlPlane.AppHost/Keycloak/event-control-plane-realm.json");
        var temporaryPath = Path.Combine(
            Path.GetTempPath(),
            $"control-plane-realm-parity-{Guid.NewGuid():N}.json");

        try
        {
            var source = await File.ReadAllTextAsync(sourcePath);
            var mutated = source
                .Replace(BffClientId, "event-control-plane-blazor", StringComparison.Ordinal)
                .Replace(RolesScope, "roles", StringComparison.Ordinal);
            await File.WriteAllTextAsync(temporaryPath, mutated);

            var violations = CollectRealmParityViolations(temporaryPath);
            var diagnostic = string.Join(Environment.NewLine, violations);
            await Assert.That(diagnostic).Contains("legacy BFF client ID");
            await Assert.That(diagnostic).Contains("generic roles scope");
        }
        finally
        {
            File.Delete(temporaryPath);
        }

        await Assert.That(File.Exists(temporaryPath)).IsFalse();
    }

    private static List<string> CollectRealmParityViolations(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var root = document.RootElement;
        var violations = new List<string>();
        var clients = root.GetProperty("clients").EnumerateArray().ToArray();
        var clientIds = clients
            .Select(client => client.GetProperty("clientId").GetString() ?? string.Empty)
            .Order(StringComparer.Ordinal)
            .ToArray();
        string[] expectedClientIds =
        [
            ApiClientId,
            "event-control-plane-invalid-audience-test",
            "event-control-plane-invalid-azp-test",
            "event-control-plane-missing-scope-test",
            "event-control-plane-test",
            PartnerClientId,
            BffClientId
        ];
        if (!clientIds.SequenceEqual(expectedClientIds.Order(StringComparer.Ordinal), StringComparer.Ordinal))
        {
            violations.Add("client IDs differ from production plus direct-grant test clients");
        }

        if (clientIds.Contains("event-control-plane-blazor", StringComparer.Ordinal))
        {
            violations.Add("legacy BFF client ID event-control-plane-blazor");
        }

        var scopes = root.GetProperty("clientScopes").EnumerateArray().ToArray();
        if (scopes.Any(scope => scope.GetProperty("name").GetString() == "roles"))
        {
            violations.Add("generic roles scope");
        }

        var rolesScopes = scopes
            .Where(scope => scope.GetProperty("name").GetString() == RolesScope)
            .ToArray();
        if (rolesScopes.Length != 1)
        {
            violations.Add("canonical control-plane.roles scope count");
        }
        else
        {
            var mappers = rolesScopes[0].GetProperty("protocolMappers").EnumerateArray().ToArray();
            if (mappers.Length != 1
                || mappers[0].GetProperty("name").GetString() != "control-plane realm roles"
                || mappers[0].GetProperty("protocolMapper").GetString()
                    != "oidc-usermodel-realm-role-mapper")
            {
                violations.Add("control-plane.roles mapper identity");
            }
            else
            {
                var config = mappers[0].GetProperty("config");
                if (config.GetProperty("claim.name").GetString() != "realm_access.roles"
                    || config.GetProperty("access.token.claim").GetString() != "true"
                    || config.GetProperty("id.token.claim").GetString() != "false"
                    || config.GetProperty("userinfo.token.claim").GetString() != "false")
                {
                    violations.Add("control-plane.roles mapper is not access-token-only");
                }
            }
        }

        var bffClients = clients
            .Where(client => client.GetProperty("clientId").GetString() == BffClientId)
            .ToArray();
        if (bffClients.Length != 1)
        {
            violations.Add("canonical BFF client count");
        }
        else
        {
            var bff = bffClients[0];
            var defaultScopes = bff.GetProperty("defaultClientScopes")
                .EnumerateArray()
                .Select(scope => scope.GetString() ?? string.Empty)
                .ToArray();
            if (!defaultScopes.Contains(RolesScope, StringComparer.Ordinal)
                || defaultScopes.Contains("roles", StringComparer.Ordinal))
            {
                violations.Add("BFF role scope attachment");
            }

            ValidateAudienceMapper(bff, violations, "BFF");
        }

        var productionClientIds = new HashSet<string>(
            [ApiClientId, BffClientId, PartnerClientId],
            StringComparer.Ordinal);
        foreach (var client in clients)
        {
            var clientId = client.GetProperty("clientId").GetString() ?? string.Empty;
            var directGrant = client.TryGetProperty("directAccessGrantsEnabled", out var directGrantProperty)
                && directGrantProperty.GetBoolean();
            if (productionClientIds.Contains(clientId) && directGrant)
            {
                violations.Add($"production client enables direct grant: {clientId}");
            }

            if (!productionClientIds.Contains(clientId) && !directGrant)
            {
                violations.Add($"development client is not direct-grant-only: {clientId}");
            }
        }

        var partnerClients = clients
            .Where(client => client.GetProperty("clientId").GetString() == PartnerClientId)
            .ToArray();
        if (partnerClients.Length != 1)
        {
            violations.Add("partner automation client count");
        }
        else
        {
            ValidateAudienceMapper(partnerClients[0], violations, "partner automation");
        }

        return violations;
    }

    private static void ValidateAudienceMapper(
        JsonElement client,
        List<string> violations,
        string clientName)
    {
        var mappers = client.GetProperty("protocolMappers")
            .EnumerateArray()
            .Where(mapper => mapper.GetProperty("name").GetString()
                == "event-control-plane-api-audience")
            .ToArray();
        if (mappers.Length != 1)
        {
            violations.Add($"{clientName} audience mapper count");
            return;
        }

        var mapper = mappers[0];
        var config = mapper.GetProperty("config");
        if (mapper.GetProperty("protocolMapper").GetString() != "oidc-audience-mapper"
            || config.GetProperty("included.client.audience").GetString() != ApiClientId
            || config.GetProperty("id.token.claim").GetString() != "false"
            || config.GetProperty("access.token.claim").GetString() != "true")
        {
            violations.Add($"{clientName} audience mapper shape");
        }
    }

    private static async Task<ValidationRunResult> RunValidatorAsync(
        string realm,
        string authority)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "/bin/sh",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        startInfo.ArgumentList.Add(PathInRepository(
            "docker/production-validation/validate-production-environment.sh"));
        startInfo.Environment.Clear();
        startInfo.Environment["PATH"] = "/usr/bin:/bin";
        startInfo.Environment["CONTROL_PLANE_POSTGRES_PASSWORD"] = DisposableSecrets[0];
        startInfo.Environment["KEYCLOAK_ADMIN_CLIENT_SECRET"] = DisposableSecrets[1];
        startInfo.Environment["KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET"] = DisposableSecrets[2];
        startInfo.Environment["KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_SECRET"] =
            DisposableSecrets[3];
        startInfo.Environment["CONTROL_PLANE_API_PUBLIC_URL"] = "https://control-api.ops.invalid";
        startInfo.Environment["CONTROL_PLANE_BLAZOR_PUBLIC_URL"] = "https://control.ops.invalid";
        startInfo.Environment["CONTROL_PLANE_OIDC_AUTHORITY"] = authority;
        startInfo.Environment["KEYCLOAK_INTERNAL_URL"] = "https://identity-internal.ops.invalid";
        startInfo.Environment["KEYCLOAK_REALM"] = realm;
        startInfo.Environment["KEYCLOAK_CONTROL_PLANE_PARTNER_ACCOUNT_ID"] =
            "01980e90-4a80-7aaa-8bbb-000000000002";
        startInfo.Environment["CONTROL_PLANE_PARTNER_DISPLAY_NAME"] =
            "Disposable validation partner";

        using var process = new Process { StartInfo = startInfo };
        process.Start();
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }

            throw;
        }

        var output = await stdoutTask;
        var error = await stderrTask;
        return new ValidationRunResult(process.ExitCode, output + error);
    }

    private static async Task AssertSecretsAreAbsent(string output)
    {
        foreach (var secret in DisposableSecrets)
        {
            await Assert.That(output).DoesNotContain(secret);
        }
    }

    private static Dictionary<string, string> ReadEnvironmentExample() =>
        File.ReadLines(PathInRepository(".env.example"))
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Select(line => line.Split('=', 2))
            .ToDictionary(parts => parts[0], parts => parts[1], StringComparer.Ordinal);

    private static string PathInRepository(string relativePath) =>
        Path.Combine(RepositoryRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

    private static string FindRepositoryRoot()
    {
        var configuredRoot = Environment.GetEnvironmentVariable("CONTROL_PLANE_REPOSITORY_ROOT");
        if (!string.IsNullOrWhiteSpace(configuredRoot)
            && File.Exists(Path.Combine(configuredRoot, "Event.ControlPlane.slnx")))
        {
            return Path.GetFullPath(configuredRoot);
        }

        var workingDirectory = Directory.GetCurrentDirectory();
        if (File.Exists(Path.Combine(workingDirectory, "Event.ControlPlane.slnx")))
        {
            return workingDirectory;
        }

        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null
            && !File.Exists(Path.Combine(directory.FullName, "Event.ControlPlane.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new DirectoryNotFoundException("Could not locate Event.ControlPlane.slnx.");
    }

    private sealed record ValidationRunResult(int ExitCode, string CombinedOutput);
}
