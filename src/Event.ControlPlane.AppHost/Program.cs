// ABOUTME: Orchestrates the private Control Plane API, migration service, and Blazor host locally.
// ABOUTME: Keeps AppHost free of domain behavior and lower-layer library references.

using System.Text.Json;

var builder = DistributedApplication.CreateBuilder(args);

const string KeycloakApiClientId = "event-control-plane-api";
const string KeycloakBlazorClientId = "event-control-plane-blazor";
const string KeycloakBlazorClientSecret = "local-development-only";
const string KeycloakPartnerMachineClientId = "event-control-plane-partner-automation";
const string KeycloakAuthority = "http://localhost:8180/realms/event-control-plane";
const string ControlPlaneApiBaseUrl = "http://localhost:7101/";
var keycloakImportDirectory = Path.Combine(
    builder.AppHostDirectory,
    "Keycloak");
var partnerAccountId = ReadPartnerAccountId(
    Path.Combine(keycloakImportDirectory, "event-control-plane-realm.json"));
var keycloak = builder.AddContainer("keycloak", "quay.io/keycloak/keycloak", "26.5.2")
    .WithArgs("start-dev", "--import-realm")
    .WithEnvironment("KC_BOOTSTRAP_ADMIN_USERNAME", "admin")
    .WithEnvironment("KC_BOOTSTRAP_ADMIN_PASSWORD", "local-development-only")
    .WithEnvironment("KC_HEALTH_ENABLED", "true")
    .WithBindMount(
        keycloakImportDirectory,
        "/opt/keycloak/data/import",
        isReadOnly: true)
    .WithHttpEndpoint(targetPort: 8080, port: 8180, name: "http")
    .WithHttpEndpoint(targetPort: 9000, port: 9100, name: "management")
    .WithHttpHealthCheck("/health/ready", endpointName: "management");
var database = builder.AddPostgres("postgres")
    .AddDatabase("ControlPlaneDb");
var migrationService = builder.AddProject<Projects.Event_ControlPlane_MigrationService>(
        "control-plane-migrationservice")
    .WithReference(database)
    .WithEnvironment(
        "PartnerBootstrap__PartnerAccountId",
        partnerAccountId)
    .WithEnvironment(
        "PartnerBootstrap__DisplayName",
        "Local Development Partner")
    .WaitFor(database);
var localStateDirectory = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "Event.ControlPlane",
    "Development");
var api = builder.AddProject<Projects.Event_ControlPlane_API>("control-plane-api")
    .WithHttpEndpoint(port: 7101, name: "http")
    .WithHttpEndpoint(targetPort: 9090, port: 7103, name: "management")
    .WithEnvironment("DOTNET_ENVIRONMENT", "Development")
    .WithEnvironment("ApiJwt__Authority", KeycloakAuthority)
    .WithEnvironment("ApiJwt__Audience", KeycloakApiClientId)
    .WithEnvironment("ApiJwt__AuthorizedParties__0", KeycloakBlazorClientId)
    .WithEnvironment("ApiJwt__AuthorizedParties__1", "event-control-plane-test")
    .WithEnvironment("ApiJwt__AuthorizedParties__2", "event-control-plane-missing-scope-test")
    .WithEnvironment("PartnerMachineJwt__Authority", KeycloakAuthority)
    .WithEnvironment("PartnerMachineJwt__Audience", KeycloakApiClientId)
    .WithEnvironment("PartnerMachineJwt__AuthorizedParties__0", KeycloakPartnerMachineClientId)
    .WithEnvironment("EventStack__ControlPlanePublicUrl", ControlPlaneApiBaseUrl)
    .WithReference(database)
    .WithEnvironment(
        "CredentialProtection__KeyDirectory",
        Path.Combine(localStateDirectory, "data-protection-keys"))
    .WithEnvironment(
        "CredentialProtection__CredentialDirectory",
        Path.Combine(localStateDirectory, "credentials"))
    .WaitForCompletion(migrationService)
    .WaitFor(keycloak);

builder.AddProject<Projects.Event_ControlPlane_Blazor>("control-plane-blazor")
    .WithHttpEndpoint(port: 7102, name: "http")
    .WithEnvironment("DOTNET_ENVIRONMENT", "Development")
    .WithEnvironment("BlazorOidc__Authority", KeycloakAuthority)
    .WithEnvironment("BlazorOidc__ClientId", KeycloakBlazorClientId)
    .WithEnvironment("BlazorOidc__ClientSecret", KeycloakBlazorClientSecret)
    .WithEnvironment("ControlPlaneApi__BaseUrl", ControlPlaneApiBaseUrl)
    .WithEnvironment(
        "BffSession__KeyDirectory",
        Path.Combine(localStateDirectory, "bff-data-protection-keys"))
    .WithEnvironment(
        "BffSession__SessionDirectory",
        Path.Combine(localStateDirectory, "bff-sessions"))
    .WithReference(api)
    .WaitFor(keycloak)
    .WaitFor(api);

builder.Build().Run();

static string ReadPartnerAccountId(string realmPath)
{
    using var document = JsonDocument.Parse(File.ReadAllText(realmPath));
    var values = document.RootElement.GetProperty("clients")
        .EnumerateArray()
        .Where(client => client.GetProperty("clientId").GetString()
            == "event-control-plane-partner-automation")
        .SelectMany(client => client.GetProperty("protocolMappers").EnumerateArray())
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
