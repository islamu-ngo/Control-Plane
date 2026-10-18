// ABOUTME: Orchestrates the private Control Plane API, migration service, and Blazor host locally.
// ABOUTME: Keeps AppHost free of domain behavior and lower-layer library references.

using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.Configuration;

var builder = DistributedApplication.CreateBuilder(args);
bool securityContractFullGraph = builder.Configuration.GetValue<bool>("SecurityContractFullGraph");
string? securityContractStateRoot = builder.Configuration["SecurityContractStateRoot"];
string? securityContractApiProxyUrl = builder.Configuration["SecurityContractApiProxyUrl"];
if (securityContractFullGraph
    && (string.IsNullOrWhiteSpace(securityContractStateRoot)
        || !Path.IsPathRooted(securityContractStateRoot)))
{
    throw new InvalidOperationException(
        "SecurityContractStateRoot must be an absolute path for the full security contract graph.");
}

if (!string.IsNullOrWhiteSpace(securityContractApiProxyUrl)
    && (!securityContractFullGraph
        || !Uri.TryCreate(securityContractApiProxyUrl, UriKind.Absolute, out Uri? proxyUri)
        || proxyUri.Scheme != Uri.UriSchemeHttp
        || !proxyUri.IsLoopback
        || !string.IsNullOrEmpty(proxyUri.UserInfo)
        || proxyUri.Port <= 0
        || proxyUri.AbsolutePath != "/"
        || !string.IsNullOrEmpty(proxyUri.Query)
        || !string.IsNullOrEmpty(proxyUri.Fragment)))
{
    throw new InvalidOperationException(
        "SecurityContractApiProxyUrl requires the full security graph and an absolute loopback HTTP URL.");
}

if (securityContractFullGraph && string.IsNullOrWhiteSpace(securityContractApiProxyUrl))
{
    throw new InvalidOperationException(
        "SecurityContractApiProxyUrl is required for the full security contract graph.");
}

const string KeycloakApiClientId = "event-control-plane-api";
const string KeycloakBlazorClientId = "islamu-event-control-plane";
const string KeycloakBlazorClientSecret = "local-development-only";
const string KeycloakPartnerMachineClientId = "event-control-plane-partner-automation";
const string CerbosImage =
    "ghcr.io/cerbos/cerbos@sha256:c3fe64202e3793b7e9c41c5cbfcf390a51fb28ebce0a7d70754155e70db839c4";
const string CerbosPolicyBundleVersion = "20260715_1";
const string SvixImage =
    "svix/svix-server@sha256:cd3a1c68b65c4ed32552eaaedea6cf323122428db73c43438a832b314e8e0ac8";
const string SvixMainSecret = "local-development-svix-main-secret-20260715";
const string SvixJwtSecret = "local-development-svix-jwt-secret-20260715";
string svixAuthToken = CreateSvixAuthToken(SvixJwtSecret);
var keycloakImportDirectory = Path.Combine(
    builder.AppHostDirectory,
    "Keycloak");
var partnerAccountId = ReadPartnerAccountIdAndValidateRealm(
    Path.Combine(keycloakImportDirectory, "ISLAMU-Control-Plane-Admin-realm.json"));
var keycloak = builder.AddContainer("keycloak", "quay.io/keycloak/keycloak", "26.5.2")
    .WithArgs("start-dev", "--import-realm")
    .WithEnvironment("KC_BOOTSTRAP_ADMIN_USERNAME", "admin")
    .WithEnvironment("KC_BOOTSTRAP_ADMIN_PASSWORD", "local-development-only")
    .WithEnvironment("KC_HEALTH_ENABLED", "true")
    .WithBindMount(
        keycloakImportDirectory,
        "/opt/keycloak/data/import",
        isReadOnly: true)
    .WithHttpEndpoint(
        targetPort: 8080,
        port: securityContractFullGraph ? null : 8180,
        name: "http")
    .WithHttpEndpoint(
        targetPort: 9000,
        port: securityContractFullGraph ? null : 9100,
        name: "management")
    .WithHttpHealthCheck("/health/ready", endpointName: "management");
var keycloakAuthority = ReferenceExpression.Create(
    $"{keycloak.GetEndpoint("http").Property(EndpointProperty.Url)}/realms/ISLAMU-Control-Plane-Admin");
var postgres = builder.AddPostgres("postgres");
var database = postgres.AddDatabase("ControlPlaneDb");
var svixPostgres = builder
    .AddContainer("svix-postgres", "postgres", "18-alpine")
    .WithEnvironment("POSTGRES_PASSWORD", "local-development-svix-postgres")
    .WithEnvironment("POSTGRES_DB", "svix")
    .WithEndpoint(targetPort: 5432, name: "tcp");
var cerbosPolicyDirectory = Path.Combine(builder.AppHostDirectory, "..", "..", "policies", "cerbos");
var cerbosConfiguration = Path.Combine(builder.AppHostDirectory, "..", "..", "docker", "cerbos", "cerbos.yaml");
var cerbosPolicyValidation = builder
    .AddContainer("cerbos-policy-validation", CerbosImage)
    .WithArgs("compile", "/policies")
    .WithBindMount(cerbosPolicyDirectory, "/policies", isReadOnly: true)
    .WithContainerRuntimeArgs(
        "--network=none",
        "--cap-drop=ALL",
        "--security-opt=no-new-privileges");
var cerbos = builder
    .AddContainer("cerbos-authorization", CerbosImage)
    .WithArgs("server", "--config=/config/cerbos.yaml")
    .WithEnvironment("CERBOS_CONFIG", "/config/cerbos.yaml")
    .WithBindMount(cerbosPolicyDirectory, "/policies", isReadOnly: true)
    .WithBindMount(cerbosConfiguration, "/config/cerbos.yaml", isReadOnly: true)
    .WithContainerRuntimeArgs(
        "--cap-drop=ALL",
        "--security-opt=no-new-privileges")
    .WithHttpEndpoint(targetPort: 3592, name: "http")
    .WithEndpoint(targetPort: 3593, name: "grpc", scheme: "http")
    .WithHttpHealthCheck("/_cerbos/health", endpointName: "http")
    .WaitForCompletion(cerbosPolicyValidation);
var svix = builder
    .AddContainer("svix", SvixImage)
    .WithEnvironment("WAIT_FOR", "true")
    .WithEnvironment(
        "SVIX_DB_DSN",
        "postgresql://postgres:local-development-svix-postgres@svix-postgres:5432/svix")
    .WithEnvironment("SVIX_QUEUE_TYPE", "memory")
    .WithEnvironment("SVIX_CACHE_TYPE", "memory")
    .WithEnvironment("SVIX_MAIN_SECRET", SvixMainSecret)
    .WithEnvironment("SVIX_JWT_SECRET", SvixJwtSecret)
    .WithHttpEndpoint(targetPort: 8071, name: "http")
    .WithHttpHealthCheck("/api/v1/health/", endpointName: "http")
    .WaitFor(svixPostgres);
if (builder.Configuration.GetValue<bool>("PlatformDependenciesOnly"))
{
    string repositoryRoot = Path.GetFullPath(Path.Combine(builder.AppHostDirectory, "..", ".."));
    builder.AddDockerfile(
            "svix-receiver",
            repositoryRoot,
            "tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/SvixReceiver/Dockerfile")
        .WithHttpEndpoint(targetPort: 8080, name: "http")
        .WithHttpHealthCheck("/health", endpointName: "http");
    svix.WithEnvironment(
        "SVIX_WHITELIST_SUBNETS",
        "[\"172.16.0.0/12\",\"fc00::/7\"]");
    builder.Build().Run();
    return;
}

if (securityContractFullGraph)
{
    string repositoryRoot = Path.GetFullPath(Path.Combine(builder.AppHostDirectory, "..", ".."));
    builder.AddDockerfile(
            "svix-receiver",
            repositoryRoot,
            "tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/SvixReceiver/Dockerfile")
        .WithHttpEndpoint(targetPort: 8080, name: "http")
        .WithHttpHealthCheck("/health", endpointName: "http");
    svix.WithEnvironment(
        "SVIX_WHITELIST_SUBNETS",
        "[\"172.16.0.0/12\",\"fc00::/7\"]");
}

var localStateDirectory = securityContractFullGraph
    ? Path.Combine(Path.GetFullPath(securityContractStateRoot!), "runtime")
    : Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Event.ControlPlane",
        "Development");
string migrationKeyDirectory = securityContractFullGraph
    ? Path.Combine(localStateDirectory, "migration-data-protection-keys")
    : "/tmp/control-plane-migration-keys";
string migrationCredentialDirectory = securityContractFullGraph
    ? Path.Combine(localStateDirectory, "migration-credentials")
    : "/tmp/control-plane-migration-credentials";

var migrationService = builder.AddProject<Projects.Event_ControlPlane_MigrationService>(
        "control-plane-migrationservice")
    .WithReference(database)
    .WithEnvironment(
        "PartnerBootstrap__PartnerAccountId",
        partnerAccountId)
    .WithEnvironment(
        "PartnerBootstrap__DisplayName",
        "Local Development Partner")
    .WithEnvironment("CredentialProtection__KeyDirectory", migrationKeyDirectory)
    .WithEnvironment("CredentialProtection__CredentialDirectory", migrationCredentialDirectory)
    .WithEnvironment("Svix__Endpoint", svix.GetEndpoint("http"))
    .WithEnvironment("Svix__AuthToken", svixAuthToken)
    .WithEnvironment("Svix__AllowInsecureLocalHttp", "true")
    .WaitFor(database)
    .WaitFor(svix);
var api = builder.AddProject<Projects.Event_ControlPlane_API>("control-plane-api")
    .WithHttpEndpoint(port: securityContractFullGraph ? null : 7101, name: "http")
    .WithHttpEndpoint(
        targetPort: 9090,
        port: securityContractFullGraph ? null : 7103,
        name: "management")
    .WithEnvironment("DOTNET_ENVIRONMENT", "Development")
    .WithEnvironment("ApiJwt__Authority", keycloakAuthority)
    .WithEnvironment("ApiJwt__Audience", KeycloakApiClientId)
    .WithEnvironment("ApiJwt__AuthorizedParties__0", KeycloakBlazorClientId)
    .WithEnvironment("PartnerMachineJwt__Authority", keycloakAuthority)
    .WithEnvironment("PartnerMachineJwt__Audience", KeycloakApiClientId)
    .WithEnvironment("PartnerMachineJwt__AuthorizedParties__0", KeycloakPartnerMachineClientId)
    .WithReference(database)
    .WithEnvironment(
        "CredentialProtection__KeyDirectory",
        Path.Combine(localStateDirectory, "data-protection-keys"))
    .WithEnvironment(
        "CredentialProtection__CredentialDirectory",
        Path.Combine(localStateDirectory, "credentials"))
    .WithEnvironment(
        "ControlPlaneInitialization__DeploymentSecret",
        "local-development-initialization-secret")
    .WithEnvironment("Cerbos__Endpoint", cerbos.GetEndpoint("grpc"))
    .WithEnvironment("Cerbos__PolicyBundleVersion", CerbosPolicyBundleVersion)
    .WithEnvironment("Svix__Endpoint", svix.GetEndpoint("http"))
    .WithEnvironment("Svix__AuthToken", svixAuthToken)
    .WithEnvironment("Svix__AllowInsecureLocalHttp", "true")
    .WaitForCompletion(migrationService)
    .WaitFor(keycloak)
    .WaitFor(cerbos)
    .WaitFor(svix);
api.WithEnvironment("EventStack__ControlPlanePublicUrl", api.GetEndpoint("http"));

var blazor = builder.AddProject<Projects.Event_ControlPlane_Blazor>("control-plane-blazor")
    .WithHttpEndpoint(port: securityContractFullGraph ? null : 7102, name: "http")
    .WithEnvironment("DOTNET_ENVIRONMENT", "Development")
    .WithEnvironment("BlazorOidc__Authority", keycloakAuthority)
    .WithEnvironment("BlazorOidc__ClientId", KeycloakBlazorClientId)
    .WithEnvironment("BlazorOidc__ClientSecret", KeycloakBlazorClientSecret)
    .WithEnvironment(
        "BffSession__KeyDirectory",
        Path.Combine(localStateDirectory, "bff-data-protection-keys"))
    .WithEnvironment(
        "BffSession__SessionDirectory",
        Path.Combine(localStateDirectory, "bff-sessions"));
if (securityContractFullGraph)
{
    blazor.WithEnvironment("ControlPlaneApi__BaseUrl", securityContractApiProxyUrl);
}
else
{
    blazor.WithEnvironment("ControlPlaneApi__BaseUrl", api.GetEndpoint("http"));
}

blazor
    .WithReference(api)
    .WaitFor(keycloak)
    .WaitFor(api);

builder.Build().Run();

static string CreateSvixAuthToken(string secret)
{
    var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    string header = Base64Url(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}"));
    byte[] payloadBytes = JsonSerializer.SerializeToUtf8Bytes(new
    {
        iat = now,
        nbf = now - 5,
        iss = "svix-server",
        sub = "org_control_plane_development"
    });
    string payload = Base64Url(payloadBytes);
    byte[] signature = HMACSHA256.HashData(
        Encoding.UTF8.GetBytes(secret),
        Encoding.ASCII.GetBytes($"{header}.{payload}"));
    return $"{header}.{payload}.{Base64Url(signature)}";
}

static string Base64Url(byte[] value) =>
    Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');

static string ReadPartnerAccountIdAndValidateRealm(string realmPath)
{
    using var document = JsonDocument.Parse(File.ReadAllText(realmPath));
    var root = document.RootElement;
    var clients = root.GetProperty("clients").EnumerateArray().ToArray();
    string[] expectedClientIds =
    [
        KeycloakApiClientId,
        KeycloakBlazorClientId,
        KeycloakPartnerMachineClientId
    ];
    var actualClientIds = clients
        .Select(client => client.GetProperty("clientId").GetString() ?? string.Empty)
        .Order(StringComparer.Ordinal)
        .ToArray();
    if (root.GetProperty("realm").GetString() != "ISLAMU-Control-Plane-Admin"
        || !actualClientIds.SequenceEqual(expectedClientIds.Order(StringComparer.Ordinal), StringComparer.Ordinal)
        || clients.Any(client => client.GetProperty("directAccessGrantsEnabled").GetBoolean()))
    {
        throw new InvalidOperationException(
            "The development realm must contain only the canonical clients with direct grants disabled.");
    }

    var api = clients.Single(client =>
        client.GetProperty("clientId").GetString() == KeycloakApiClientId);
    var bff = clients.Single(client =>
        client.GetProperty("clientId").GetString() == KeycloakBlazorClientId);
    var partner = clients.Single(client =>
        client.GetProperty("clientId").GetString() == KeycloakPartnerMachineClientId);
    if (!api.GetProperty("bearerOnly").GetBoolean()
        || api.GetProperty("standardFlowEnabled").GetBoolean()
        || bff.GetProperty("publicClient").GetBoolean()
        || bff.GetProperty("clientAuthenticatorType").GetString() != "client-secret"
        || !bff.GetProperty("standardFlowEnabled").GetBoolean()
        || bff.GetProperty("attributes").GetProperty("pkce.code.challenge.method").GetString() != "S256"
        || partner.GetProperty("publicClient").GetBoolean()
        || partner.GetProperty("standardFlowEnabled").GetBoolean()
        || !partner.GetProperty("serviceAccountsEnabled").GetBoolean())
    {
        throw new InvalidOperationException(
            "The development realm client flows do not match the canonical identity contract.");
    }

    ValidateAudienceMapper(bff);
    ValidateSubjectMapper(bff);
    ValidateAudienceMapper(partner);
    var values = partner.GetProperty("protocolMappers").EnumerateArray()
        .Where(mapper => mapper.GetProperty("name").GetString() == "partner-account-id")
        .Select(mapper => mapper.GetProperty("config").GetProperty("claim.value").GetString())
        .Where(value => value is not null)
        .ToArray();
    if (values.Length != 1
        || !Guid.TryParse(values[0], out var partnerAccountId)
        || partnerAccountId.Version != 7)
    {
        throw new InvalidOperationException(
            "The development realm must define one UUIDv7 partner machine binding.");
    }

    return values[0]!;
}

static void ValidateSubjectMapper(JsonElement client)
{
    var mappers = client.GetProperty("protocolMappers").EnumerateArray()
        .Where(mapper => mapper.GetProperty("name").GetString() == "subject")
        .ToArray();
    if (mappers.Length != 1
        || mappers[0].GetProperty("protocolMapper").GetString() != "oidc-sub-mapper"
        || mappers[0].GetProperty("config")
            .GetProperty("access.token.claim").GetString() != "true")
    {
        throw new InvalidOperationException(
            "The development realm must emit one stable subject in human access tokens.");
    }
}

static void ValidateAudienceMapper(JsonElement client)
{
    var mappers = client.GetProperty("protocolMappers").EnumerateArray()
        .Where(mapper => mapper.GetProperty("name").GetString()
            == "event-control-plane-api-audience")
        .ToArray();
    if (mappers.Length != 1
        || mappers[0].GetProperty("protocolMapper").GetString() != "oidc-audience-mapper"
        || mappers[0].GetProperty("config")
            .GetProperty("included.client.audience").GetString() != KeycloakApiClientId)
    {
        throw new InvalidOperationException(
            "The development realm must emit the canonical API audience exactly once.");
    }
}
