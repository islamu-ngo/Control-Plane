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

        await Assert.That(requestBodies).Count().IsEqualTo(31);
        foreach (JsonElement requestBody in requestBodies)
        {
            await Assert.That(requestBody.GetProperty("content")
                    .EnumerateObject()
                    .Select(content => content.Name))
                .IsEquivalentTo(["application/json"]);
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
        app.MapControllers()
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        IOpenApiDocumentProvider provider = app.Services
            .GetRequiredKeyedService<IOpenApiDocumentProvider>("v1");
        OpenApiDocument openApi = await provider.GetOpenApiDocumentAsync(default);
        string json = await openApi.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_0);
        return JsonDocument.Parse(json);
    }
}
