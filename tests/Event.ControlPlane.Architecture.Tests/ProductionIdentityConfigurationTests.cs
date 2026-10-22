// ABOUTME: Locks the private Control Plane production realm default and local identity fixture parity.
// ABOUTME: Exercises networkless input validation and locks identity/bootstrap operational documentation.

using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Event.ControlPlane.Architecture.Tests;

[SupportedOSPlatform("linux")]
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
        "Partner-D0v2pQ5rT7wY9zB1",
        "Initialization-E1w3qR6sV8xZ0bC2",
        "Svix-F2x4rS7tW9yB1cD3"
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
            PathInRepository("src/Event.ControlPlane.AppHost/Keycloak/ISLAMU-Control-Plane-Admin-realm.json"));

        if (!program.Contains(
                $"const string KeycloakBlazorClientId = \"{BffClientId}\";",
                StringComparison.Ordinal))
        {
            violations.Add("AppHost BFF client ID is not canonical");
        }

        if (!program.Contains("keycloak.GetEndpoint(\"http\")", StringComparison.Ordinal)
            || !program.Contains("EndpointProperty.Url", StringComparison.Ordinal)
            || !program.Contains($"/realms/{DedicatedRealm}", StringComparison.Ordinal))
        {
            violations.Add("AppHost OIDC authority is not canonical");
        }

        if (program.Contains("event-control-plane-blazor", StringComparison.Ordinal))
        {
            violations.Add("AppHost retains legacy BFF client ID");
        }

        if (program.Contains("event-control-plane-test", StringComparison.Ordinal)
            || program.Contains("event-control-plane-missing-scope-test", StringComparison.Ordinal))
        {
            violations.Add("AppHost retains direct-grant test client allowlists");
        }

        var provisioner = await File.ReadAllTextAsync(
            PathInRepository("docker/keycloak/provision-control-plane-client.sh"));
        var compose = await File.ReadAllTextAsync(PathInRepository("compose.production.yaml"));
        if (!provisioner.Contains(
                "KEYCLOAK_CONTROL_PLANE_CLIENT_ID=\"islamu-event-control-plane\"",
                StringComparison.Ordinal)
            || !provisioner.Contains(
                "KEYCLOAK_CONTROL_PLANE_API_CLIENT_ID=\"event-control-plane-api\"",
                StringComparison.Ordinal)
            || !provisioner.Contains(
                "KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_ID=\"event-control-plane-partner-automation\"",
                StringComparison.Ordinal)
            || provisioner.Contains("KEYCLOAK_CONTROL_PLANE_CLIENT_ID:-", StringComparison.Ordinal)
            || compose.Contains("${KEYCLOAK_CONTROL_PLANE_CLIENT_ID", StringComparison.Ordinal)
            || compose.Contains("${KEYCLOAK_CONTROL_PLANE_API_CLIENT_ID", StringComparison.Ordinal)
            || compose.Contains("${KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_ID", StringComparison.Ordinal))
        {
            violations.Add("canonical client IDs remain overrideable");
        }

        var detachIndex = provisioner.IndexOf(
            "detach_all_client_scopes \"$bff_client_id\"",
            StringComparison.Ordinal);
        var attachIndex = provisioner.IndexOf(
            "for scope_name in openid profile email",
            StringComparison.Ordinal);
        if (detachIndex < 0 || attachIndex <= detachIndex)
        {
            violations.Add("BFF scopes are not normalized before exact attachment");
        }

        await Assert.That(string.Join(Environment.NewLine, violations)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task HumanAuthentication_HasNoSupersededLocalOrFallbackPaths()
    {
        var violations = new List<string>();
        var authEndpoint = await File.ReadAllTextAsync(PathInRepository(
            "src/Event.ControlPlane.Blazor/Endpoints/ControlPlaneAuthEndpointExtensions.cs"));
        var apiAuthentication = await File.ReadAllTextAsync(PathInRepository(
            "src/Event.ControlPlane.API/Authentication/ControlPlaneJwtAuthenticationExtensions.cs"));
        var projectFiles = Directory.GetFiles(
            PathInRepository("src"),
            "*.csproj",
            SearchOption.AllDirectories);

        if (authEndpoint.Contains("FindFirst(\"sid\")", StringComparison.Ordinal)
            || apiAuthentication.Contains("RequiredSingleClaim(principal, \"sid\")", StringComparison.Ordinal))
        {
            violations.Add("session identifiers remain accepted as human identity");
        }

        if (authEndpoint.Contains("Authentication is not configured.", StringComparison.Ordinal)
            || authEndpoint.Contains("if (!oidc.IsConfigured)", StringComparison.Ordinal))
        {
            violations.Add("login retains an unreachable unconfigured-provider fallback");
        }

        if (!authEndpoint.Contains(
                "ChallengeAsync(\n            OpenIdConnectDefaults.AuthenticationScheme",
                StringComparison.Ordinal)
            || authEndpoint.Contains("MapPost(\"/auth/login\"", StringComparison.Ordinal)
            || authEndpoint.Contains("MapGet(\"/auth/bootstrap", StringComparison.Ordinal)
            || authEndpoint.Contains("/auth/setup", StringComparison.Ordinal))
        {
            violations.Add("human login or bootstrap route shape is not Keycloak-only");
        }

        foreach (var projectFile in projectFiles)
        {
            var project = await File.ReadAllTextAsync(projectFile);
            if (project.Contains("Microsoft.AspNetCore.Identity", StringComparison.Ordinal))
            {
                violations.Add($"local human identity package: {Path.GetFileName(projectFile)}");
            }
        }

        var registrationOpenApi = await File.ReadAllTextAsync(PathInRepository(
            "src/Event.ControlPlane.API/OpenApi/ControlPlaneOpenApiExtensions.cs"));
        var credentialStore = PathInRepository(
            "src/Event.ControlPlane.Infrastructure/Security/ProtectedCredentialStore.cs");
        var partnerAuthentication = PathInRepository(
            "src/Event.ControlPlane.Application/Authorization/PartnerMachineAuthorizationContracts.cs");
        if (!registrationOpenApi.Contains("RegistrationChallengeScheme", StringComparison.Ordinal)
            || !File.Exists(credentialStore)
            || !File.Exists(partnerAuthentication))
        {
            violations.Add("machine or protocol credentials were removed with human fallbacks");
        }

        await Assert.That(string.Join(Environment.NewLine, violations)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task IdentityAndBootstrapDocumentation_DescribesOneFailClosedProductContract()
    {
        var documents = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["architecture"] = await File.ReadAllTextAsync(PathInRepository("docs/ARCHITECTURE.md")),
            ["security"] = await File.ReadAllTextAsync(PathInRepository("docs/SECURITY.md")),
            ["api"] = await File.ReadAllTextAsync(PathInRepository("docs/API.md")),
            ["operations"] = await File.ReadAllTextAsync(PathInRepository("docs/OPERATIONS.md")),
            ["production"] = await File.ReadAllTextAsync(PathInRepository("docs/PRODUCTION_OPERATIONS.md"))
        };
        var violations = new List<string>();
        Require(documents, violations, "architecture", "Managed and external Keycloak topologies use the same product contract.");
        Require(documents, violations, "security", "## First-owner initialization boundary");
        Require(documents, violations, "api", "## First-owner initialization");
        Require(documents, violations, "operations", "MFA policy is owned by Keycloak");
        Require(documents, violations, "production", "## First-owner initialization ceremony");
        Require(documents, violations, "production", "## Identity and bootstrap troubleshooting");
        Require(documents, violations, "production", "Offline final-Owner recovery is not first-owner setup");

        string[] prohibitedFallbackInstructions =
        [
            "use the local login",
            "use a setup login",
            "use password grant",
            "fallback login is available"
        ];
        foreach (var (name, content) in documents)
        {
            foreach (var prohibited in prohibitedFallbackInstructions)
            {
                if (content.Contains(prohibited, StringComparison.OrdinalIgnoreCase))
                {
                    violations.Add($"{name} suggests prohibited fallback: {prohibited}");
                }
            }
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
            || !source.Contains("KEYCLOAK_REALM=\"${KEYCLOAK_REALM:-ISLAMU-Control-Plane-Admin}\"", StringComparison.Ordinal)
            || !source.Contains("dedicated realm", StringComparison.Ordinal))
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
    [Arguments(DedicatedRealm, "https://identity.ops.invalid/realms/ISLAMU-Control-Plane-Admin")]
    public async Task ProductionValidator_AcceptsDedicatedRealm(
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
    [Arguments(DedicatedRealm, "https://identity.ops.invalid/realms/ISLAMU-Control-Plane-Admin/", "CONTROL_PLANE_OIDC_AUTHORITY")]
    [Arguments("ISLAMU", "https://identity.ops.invalid/realms/ISLAMU-Control-Plane-Admin", "KEYCLOAK_REALM")]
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
    [Arguments("http://svix.ops.invalid", "Svix-F2x4rS7tW9yB1cD3", "SVIX_ENDPOINT")]
    [Arguments("https://svix.ops.invalid", "short", "SVIX_AUTH_TOKEN")]
    public async Task ProductionValidator_RejectsMalformedSvixBeforeNetwork(
        string endpoint,
        string token,
        string expectedVariable)
    {
        var result = await RunValidatorAsync(
            DedicatedRealm,
            "https://identity.ops.invalid/realms/ISLAMU-Control-Plane-Admin",
            endpoint,
            token);

        await Assert.That(result.ExitCode).IsNotEqualTo(0);
        await Assert.That(result.CombinedOutput).Contains(expectedVariable);
        await AssertSecretsAreAbsent(result.CombinedOutput);
    }

    [Test]
    public async Task RealmParityCheck_DetectsLegacyClientAndGenericRolesMapper()
    {
        var sourcePath = PathInRepository(
            "src/Event.ControlPlane.AppHost/Keycloak/ISLAMU-Control-Plane-Admin-realm.json");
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
        if (root.GetProperty("realm").GetString() != DedicatedRealm)
        {
            violations.Add("realm name");
        }
        var clients = root.GetProperty("clients").EnumerateArray().ToArray();
        var clientIds = clients
            .Select(client => client.GetProperty("clientId").GetString() ?? string.Empty)
            .Order(StringComparer.Ordinal)
            .ToArray();
        string[] expectedClientIds =
        [
            ApiClientId,
            PartnerClientId,
            BffClientId
        ];
        if (!clientIds.SequenceEqual(expectedClientIds.Order(StringComparer.Ordinal), StringComparer.Ordinal))
        {
            violations.Add("client IDs differ from the exact API, BFF, and partner clients");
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
            if (bff.GetProperty("publicClient").GetBoolean()
                || bff.GetProperty("bearerOnly").GetBoolean()
                || bff.GetProperty("clientAuthenticatorType").GetString() != "client-secret"
                || !bff.GetProperty("standardFlowEnabled").GetBoolean()
                || bff.GetProperty("directAccessGrantsEnabled").GetBoolean()
                || bff.GetProperty("serviceAccountsEnabled").GetBoolean()
                || bff.GetProperty("attributes")
                    .GetProperty("pkce.code.challenge.method").GetString() != "S256")
            {
                violations.Add("BFF is not confidential Authorization Code plus S256 PKCE only");
            }

            var defaultScopes = bff.GetProperty("defaultClientScopes")
                .EnumerateArray()
                .Select(scope => scope.GetString() ?? string.Empty)
                .ToArray();
            string[] expectedBffScopes =
            [
                "openid",
                "profile",
                "email",
                RolesScope,
                "control-plane.operator"
            ];
            if (!defaultScopes.ToHashSet(StringComparer.Ordinal)
                .SetEquals(expectedBffScopes))
            {
                violations.Add("BFF role scope attachment");
            }

            ValidateAudienceMapper(bff, violations, "BFF");
            ValidateSubjectMapper(bff, violations);
        }

        foreach (var client in clients)
        {
            var clientId = client.GetProperty("clientId").GetString() ?? string.Empty;
            var directGrant = client.TryGetProperty("directAccessGrantsEnabled", out var directGrantProperty)
                && directGrantProperty.GetBoolean();
            if (directGrant)
            {
                violations.Add($"realm client enables direct grant: {clientId}");
            }
        }

        var api = clients.SingleOrDefault(client =>
            client.GetProperty("clientId").GetString() == ApiClientId);
        if (api.ValueKind == JsonValueKind.Undefined
            || !api.GetProperty("bearerOnly").GetBoolean()
            || api.GetProperty("standardFlowEnabled").GetBoolean()
            || api.GetProperty("serviceAccountsEnabled").GetBoolean())
        {
            violations.Add("API client is not bearer-only");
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
            var partner = partnerClients[0];
            if (partner.GetProperty("publicClient").GetBoolean()
                || partner.GetProperty("bearerOnly").GetBoolean()
                || partner.GetProperty("clientAuthenticatorType").GetString() != "client-secret"
                || partner.GetProperty("standardFlowEnabled").GetBoolean()
                || !partner.GetProperty("serviceAccountsEnabled").GetBoolean())
            {
                violations.Add("partner automation is not confidential client-credentials only");
            }

            string[] expectedPartnerScopes =
            [
                "control-plane.onboarding.create",
                "control-plane.onboarding.read",
                "control-plane.onboarding.cancel",
                "control-plane.customers.create"
            ];
            var partnerScopes = partner.GetProperty("defaultClientScopes")
                .EnumerateArray()
                .Select(scope => scope.GetString() ?? string.Empty)
                .ToHashSet(StringComparer.Ordinal);
            if (!partnerScopes.SetEquals(expectedPartnerScopes))
            {
                violations.Add("partner automation scope set");
            }

            ValidateAudienceMapper(partner, violations, "partner automation");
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

    private static void ValidateSubjectMapper(JsonElement client, List<string> violations)
    {
        var mappers = client.GetProperty("protocolMappers")
            .EnumerateArray()
            .Where(mapper => mapper.GetProperty("name").GetString() == "subject")
            .ToArray();
        if (mappers.Length != 1
            || mappers[0].GetProperty("protocolMapper").GetString() != "oidc-sub-mapper"
            || mappers[0].GetProperty("config")
                .GetProperty("access.token.claim").GetString() != "true")
        {
            violations.Add("BFF stable subject mapper");
        }
    }

    private static void Require(
        IReadOnlyDictionary<string, string> documents,
        ICollection<string> violations,
        string document,
        string requiredText)
    {
        if (!documents[document].Contains(requiredText, StringComparison.Ordinal))
        {
            violations.Add($"{document} is missing: {requiredText}");
        }
    }

    private static async Task<ValidationRunResult> RunValidatorAsync(
        string realm,
        string authority,
        string svixEndpoint = "https://svix.ops.invalid",
        string? svixToken = null)
    {
        string deploymentSecretsFile = Path.Combine(
            "/tmp", // The production validator requires a root-owned protected parent.
            $"control-plane-identity-validation-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(
            deploymentSecretsFile,
            "{\"DeploymentSecrets\":{\"database\":{\"primary\":{\"value\":\"fixture\"}}}}");
        File.SetUnixFileMode(
            deploymentSecretsFile,
            UnixFileMode.UserRead | UnixFileMode.GroupRead);
        string validatorScript = Path.Combine(
            Path.GetTempPath(),
            $"control-plane-identity-validator-{Guid.NewGuid():N}.sh");
        try
        {
            string source = await File.ReadAllTextAsync(PathInRepository(
                "docker/production-validation/validate-production-environment.sh"));
            string ownerAndGroup = await ReadOwnerAndGroupAsync(deploymentSecretsFile);
            source = source.Replace(
                "expected_deployment_secret_metadata='1654:65532:440'",
                $"expected_deployment_secret_metadata='{ownerAndGroup}:440'",
                StringComparison.Ordinal);
            await File.WriteAllTextAsync(validatorScript, source);

            var startInfo = new ProcessStartInfo
            {
                FileName = "/bin/sh",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            startInfo.ArgumentList.Add(validatorScript);
            startInfo.Environment.Clear();
            startInfo.Environment["PATH"] = "/usr/bin:/bin";
            startInfo.Environment["CONTROL_PLANE_POSTGRES_PASSWORD"] = DisposableSecrets[0];
            startInfo.Environment["KEYCLOAK_ADMIN_CLIENT_SECRET"] = DisposableSecrets[1];
            startInfo.Environment["KEYCLOAK_CONTROL_PLANE_CLIENT_SECRET"] = DisposableSecrets[2];
            startInfo.Environment["KEYCLOAK_CONTROL_PLANE_PARTNER_AUTOMATION_CLIENT_SECRET"] =
                DisposableSecrets[3];
            startInfo.Environment["CONTROL_PLANE_INITIALIZATION_SECRET"] = DisposableSecrets[4];
            startInfo.Environment["SVIX_AUTH_TOKEN"] = svixToken ?? DisposableSecrets[5];
            startInfo.Environment["SVIX_ENDPOINT"] = svixEndpoint;
            startInfo.Environment["CONTROL_PLANE_API_PUBLIC_URL"] = "https://control-api.ops.invalid";
            startInfo.Environment["CONTROL_PLANE_API_HOST"] = "control-api.ops.invalid";
            startInfo.Environment["CONTROL_PLANE_BLAZOR_PUBLIC_URL"] = "https://control.ops.invalid";
            startInfo.Environment["CONTROL_PLANE_BLAZOR_HOST"] = "control.ops.invalid";
            startInfo.Environment["CONTROL_PLANE_TRUSTED_PROXY_NETWORK"] = "172.20.0.0/16";
            startInfo.Environment["CONTROL_PLANE_DEPLOYMENT_SECRETS_FILE"] = deploymentSecretsFile;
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
        finally
        {
            File.Delete(validatorScript);
            File.Delete(deploymentSecretsFile);
        }
    }

    private static async Task<string> ReadOwnerAndGroupAsync(string path)
    {
        var startInfo = new ProcessStartInfo("/usr/bin/stat")
        {
            RedirectStandardOutput = true,
            UseShellExecute = false
        };
        startInfo.ArgumentList.Add("-c");
        startInfo.ArgumentList.Add("%u:%g");
        startInfo.ArgumentList.Add(path);

        using var process = Process.Start(startInfo)!;
        string output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        return process.ExitCode == 0
            ? output.Trim()
            : throw new InvalidOperationException("Temporary deployment-secret metadata could not be read.");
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
