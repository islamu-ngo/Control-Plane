// ABOUTME: Guards MVC request-body media types and nullable-enum schemas in generated OpenAPI.
// ABOUTME: Uses the runtime document provider so stale checked artifacts cannot mask metadata drift.

using System.Text.Json;
using Event.ControlPlane.API.OpenApi;
using Event.ControlPlane.API.Platform;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.OpenApi;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class ControlPlaneOpenApiWireParityTests
{
    private static readonly string[] ExpectedNullableEnumSchemas =
    [
        "CustomerProvisioningStorageMode",
        "CustomerProvisioningStorageModeRequest",
        "EventAuthorizationMode",
        "EventBackupProfile",
        "EventEmailMode",
        "EventKeycloakMode",
        "EventReleaseChannel",
        "EventResourceProfile",
        "FleetSort",
        "InfrastructurePlacement"
    ];

    [Test]
    public async Task MvcRequestBodies_AdvertiseOnlyApplicationJson()
    {
        using JsonDocument document = await GenerateDocumentAsync();
        JsonElement[] requestBodies = document.RootElement.GetProperty("paths")
            .EnumerateObject()
            .SelectMany(path => path.Value.EnumerateObject())
            .Where(operation => operation.Value.TryGetProperty("requestBody", out _))
            .Select(operation => operation.Value.GetProperty("requestBody"))
            .ToArray();

        await Assert.That(requestBodies).Count().IsEqualTo(32);
        foreach (JsonElement requestBody in requestBodies)
        {
            await Assert.That(requestBody.GetProperty("content")
                    .EnumerateObject()
                    .Select(content => content.Name))
                .IsEquivalentTo(["application/json"]);
        }

        string[] bodySchemas = requestBodies
            .Select(requestBody => requestBody
                .GetProperty("content")
                .GetProperty("application/json")
                .GetProperty("schema")
                .GetProperty("$ref")
                .GetString()!
                .Split('/')[^1])
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        await Assert.That(bodySchemas).Count().IsEqualTo(27);
        JsonElement schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        foreach (string schemaName in bodySchemas)
        {
            await Assert.That(schemas.GetProperty(schemaName).GetProperty("additionalProperties").GetBoolean())
                .IsFalse();
        }
    }

    [Test]
    public async Task NullableEnumSchemas_MatchTheFrozenNullabilitySet()
    {
        using JsonDocument document = await GenerateDocumentAsync();
        JsonElement schemas = document.RootElement.GetProperty("components").GetProperty("schemas");

        string[] nullableEnumSchemas = schemas.EnumerateObject()
            .Where(schema => schema.Value.TryGetProperty("enum", out JsonElement values)
                && values.EnumerateArray().Any(value => value.ValueKind == JsonValueKind.Null))
            .Select(schema => schema.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();
        await Assert.That(nullableEnumSchemas).IsEquivalentTo(ExpectedNullableEnumSchemas);
    }

    [Test]
    public async Task RetainedErasureAuthority_IsAnOptionalRequestOnlySecretContract()
    {
        using JsonDocument document = await GenerateDocumentAsync();
        JsonElement schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        JsonElement specification = schemas.GetProperty("EventDeploymentSpecificationRequest");
        string[] required = specification.GetProperty("required")
            .EnumerateArray()
            .Select(value => value.GetString()!)
            .ToArray();

        await Assert.That(required).DoesNotContain("locationPrivacyErasureDurabilityMode");
        await Assert.That(specification.GetProperty("properties")
                .GetProperty("locationPrivacyErasureDurabilityMode")
                .GetProperty("$ref")
                .GetString())
            .IsEqualTo("#/components/schemas/LocationPrivacyErasureDurabilityMode");
        await Assert.That(schemas.GetProperty("LocationPrivacyErasureDurabilityMode")
                .GetProperty("enum")
                .EnumerateArray()
                .Select(value => value.GetString()!))
            .IsEquivalentTo(["applicationDatabase", "retainedAuthority"]);

        string[] authorityOwners = schemas.EnumerateObject()
            .Where(schema => schema.Value.TryGetProperty("properties", out JsonElement properties)
                && properties.TryGetProperty("locationPrivacyAuthority", out _))
            .Select(schema => schema.Name)
            .ToArray();
        JsonElement authority = schemas.GetProperty("EventSecretReferencesRequest")
            .GetProperty("properties")
            .GetProperty("locationPrivacyAuthority");

        await Assert.That(authorityOwners).IsEquivalentTo(["EventSecretReferencesRequest"]);
        await Assert.That(authority.GetProperty("type").GetString()).IsEqualTo("string");
        await Assert.That(authority.GetProperty("nullable").GetBoolean()).IsTrue();
        await Assert.That(authority.TryGetProperty("format", out _)).IsFalse();
        await Assert.That(schemas.GetRawText().Contains("connectionString", StringComparison.OrdinalIgnoreCase))
            .IsFalse();
    }

    [Test]
    public async Task LimitedAndTimedOperations_DeclareMetadataProducedProblemsCentrally()
    {
        using JsonDocument document = await GenerateDocumentAsync();
        JsonElement[] operations = document.RootElement.GetProperty("paths")
            .EnumerateObject()
            .Where(path => path.Name.StartsWith("/api/", StringComparison.Ordinal))
            .SelectMany(path => path.Value.EnumerateObject())
            .Where(operation => operation.Name is "get" or "post" or "put" or "patch" or "delete")
            .Select(operation => operation.Value)
            .ToArray();

        await Assert.That(operations).IsNotEmpty();
        foreach (JsonElement operation in operations)
        {
            JsonElement responses = operation.GetProperty("responses");
            await AssertProblemResponseAsync(responses, "429");
            await AssertProblemResponseAsync(responses, "504");
        }
    }

    [Test]
    [Category("AuthorizationContractParity")]
    public async Task BearerOperations_DeclareAuthorizationUnavailableAsProblemDetails()
    {
        using JsonDocument document = await GenerateDocumentAsync();
        JsonElement[] operations = document.RootElement.GetProperty("paths")
            .EnumerateObject()
            .SelectMany(path => path.Value.EnumerateObject())
            .Where(operation => operation.Name is "get" or "post" or "put" or "patch" or "delete")
            .Select(operation => operation.Value)
            .Where(operation => operation.TryGetProperty("security", out JsonElement security)
                && security.EnumerateArray().Any(requirement =>
                    requirement.TryGetProperty("humanBearer", out _)
                    || requirement.TryGetProperty("partnerMachineBearer", out _)))
            .ToArray();

        await Assert.That(operations).IsNotEmpty();
        foreach (string scheme in new[] { "humanBearer", "partnerMachineBearer" })
        {
            await Assert.That(operations.Any(operation => operation.GetProperty("security")
                    .EnumerateArray().Any(requirement => requirement.TryGetProperty(scheme, out _))))
                .IsTrue();
        }

        foreach (JsonElement operation in operations)
        {
            JsonElement responses = operation.GetProperty("responses");
            await AssertProblemResponseAsync(responses, "503");
            await Assert.That(responses.GetProperty("503").GetProperty("content")
                    .GetProperty("application/problem+json").GetProperty("schema")
                    .GetProperty("$ref").GetString())
                .IsEqualTo("#/components/schemas/ProblemDetails");
        }
    }

    private static async Task AssertProblemResponseAsync(JsonElement responses, string status)
    {
        await Assert.That(responses.TryGetProperty(status, out JsonElement response)).IsTrue();
        await Assert.That(response.GetProperty("content").EnumerateObject().Select(value => value.Name))
            .IsEquivalentTo(["application/problem+json"]);
    }

    private static async Task<JsonDocument> GenerateDocumentAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Development
        });
        builder.Services.AddControlPlaneApiPlatform(builder.Configuration);
        builder.Services.AddControlPlaneOpenApi();
        builder.Services.AddControllers()
            .AddApplicationPart(typeof(ControlPlaneOpenApiExtensions).Assembly);

        await using WebApplication app = builder.Build();
        app.MapControllers();

        IOpenApiDocumentProvider provider = app.Services
            .GetRequiredKeyedService<IOpenApiDocumentProvider>("v1");
        OpenApiDocument openApi = await provider.GetOpenApiDocumentAsync(default);
        string json = await openApi.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_0);
        return JsonDocument.Parse(json);
    }
}
