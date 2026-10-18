// ABOUTME: Verifies MVC and Minimal API JSON options expose the same Control Plane wire contract.
// ABOUTME: Locks camel-case properties, strict enums, and global rejection of unknown or duplicate members.

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Event.ControlPlane.API.Deployments;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.Domain.Deployments;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class ControlPlaneMvcJsonSerializationParityTests
{
    private const string ExpectedJson =
        "{\"displayName\":\"serialization-seam\",\"state\":\"readyForReview\",\"optionalNote\":null}";

    [Test]
    public async Task MvcAndMinimalJsonOptions_SerializeCamelCaseEnumsPropertiesAndNullsIdentically()
    {
        var services = new ServiceCollection();
        services.AddControlPlaneApiPlatform(new ConfigurationBuilder().Build());
        using ServiceProvider provider = services.BuildServiceProvider();
        JsonSerializerOptions minimalOptions = provider
            .GetRequiredService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>()
            .Value.SerializerOptions;
        JsonSerializerOptions mvcOptions = provider
            .GetRequiredService<IOptions<Microsoft.AspNetCore.Mvc.JsonOptions>>()
            .Value.JsonSerializerOptions;
        var payload = new SerializationPayload(
            "serialization-seam",
            SerializationState.ReadyForReview,
            null);

        await Assert.That(JsonSerializer.Serialize(payload, minimalOptions)).IsEqualTo(ExpectedJson);
        await Assert.That(JsonSerializer.Serialize(payload, mvcOptions)).IsEqualTo(ExpectedJson);
        await Assert.That(() => JsonSerializer.Deserialize<SerializationPayload>(
                "{\"displayName\":\"serialization-seam\",\"state\":1,\"optionalNote\":null}",
                minimalOptions))
            .Throws<JsonException>();
        await Assert.That(() => JsonSerializer.Deserialize<SerializationPayload>(
                "{\"displayName\":\"serialization-seam\",\"state\":1,\"optionalNote\":null}",
                mvcOptions))
            .Throws<JsonException>();
        await Assert.That(minimalOptions.UnmappedMemberHandling)
            .IsEqualTo(JsonUnmappedMemberHandling.Disallow);
        await Assert.That(mvcOptions.UnmappedMemberHandling)
            .IsEqualTo(JsonUnmappedMemberHandling.Disallow);
        await Assert.That(minimalOptions.AllowDuplicateProperties).IsFalse();
        await Assert.That(mvcOptions.AllowDuplicateProperties).IsFalse();
        await Assert.That(() => JsonSerializer.Deserialize<SerializationPayload>(
                "{\"displayName\":\"serialization-seam\",\"state\":\"readyForReview\",\"unexpected\":true}",
                mvcOptions))
            .Throws<JsonException>();
        await Assert.That(() => JsonSerializer.Deserialize<SerializationPayload>(
                "{\"displayName\":\"first\",\"displayName\":\"second\",\"state\":\"readyForReview\"}",
                mvcOptions))
            .Throws<JsonException>();
    }

    [Test]
    public async Task DeploymentErasureDurability_UsesOptionalStrictTypedApiMapping()
    {
        var services = new ServiceCollection();
        services.AddControlPlaneApiPlatform(new ConfigurationBuilder().Build());
        using ServiceProvider provider = services.BuildServiceProvider();
        JsonSerializerOptions options = provider
            .GetRequiredService<IOptions<Microsoft.AspNetCore.Mvc.JsonOptions>>()
            .Value.JsonSerializerOptions;
        var json = JsonNode.Parse(JsonSerializer.Serialize(ValidSpecificationRequest(), options))!
            .AsObject();
        json.Remove("locationPrivacyErasureDurabilityMode");

        var omitted = JsonSerializer.Deserialize<EventDeploymentSpecificationRequest>(
            json.ToJsonString(),
            options)!;
        await Assert.That(omitted.LocationPrivacyErasureDurabilityMode)
            .IsEqualTo(LocationPrivacyErasureDurabilityMode.ApplicationDatabase);
        await Assert.That(omitted.ToInput().LocationPrivacyErasureDurabilityMode)
            .IsEqualTo(LocationPrivacyErasureDurabilityMode.ApplicationDatabase);

        json["locationPrivacyErasureDurabilityMode"] = "retainedAuthority";
        json["secrets"]!["locationPrivacyAuthority"] =
            "secret://location-privacy/authority";
        var retained = JsonSerializer.Deserialize<EventDeploymentSpecificationRequest>(
            json.ToJsonString(),
            options)!;
        await Assert.That(retained.ToInput().LocationPrivacyErasureDurabilityMode)
            .IsEqualTo(LocationPrivacyErasureDurabilityMode.RetainedAuthority);
        await Assert.That(retained.ToInput().Secrets!.LocationPrivacyAuthority)
            .IsEqualTo("secret://location-privacy/authority");
        string responseJson = JsonSerializer.Serialize(
            EventSecretReferences.Create(
                "secret://database/primary",
                "secret://setup/token",
                "secret://keycloak/client",
                null,
                null,
                null,
                null,
                null,
                "secret://location-privacy/authority"),
            options);
        await Assert.That(responseJson).DoesNotContain("locationPrivacyAuthority");
        await Assert.That(responseJson).DoesNotContain("secret://location-privacy/authority");

        json["locationPrivacyErasureDurabilityMode"] = 1;
        await Assert.That(() => JsonSerializer.Deserialize<EventDeploymentSpecificationRequest>(
                json.ToJsonString(),
                options))
            .Throws<JsonException>();
        json["locationPrivacyErasureDurabilityMode"] = "unknown";
        await Assert.That(() => JsonSerializer.Deserialize<EventDeploymentSpecificationRequest>(
                json.ToJsonString(),
                options))
            .Throws<JsonException>();
        await Assert.That(() => JsonSerializer.Serialize(
                ValidSpecificationRequest((LocationPrivacyErasureDurabilityMode)int.MaxValue),
                options))
            .Throws<JsonException>();
    }

    private static EventDeploymentSpecificationRequest ValidSpecificationRequest(
        LocationPrivacyErasureDurabilityMode locationPrivacyErasureDurabilityMode =
            LocationPrivacyErasureDurabilityMode.ApplicationDatabase) =>
        new()
        {
            SchemaVersion = EventDeploymentSpecification.CurrentSchemaVersion,
            EventDeploymentMode = EventDeploymentMode.SingleTenant,
            InfrastructurePlacement = InfrastructurePlacement.ExistingManagedResources,
            ReleaseChannel = EventReleaseChannel.Stable,
            EventVersion = "1.2.3",
            PublicBaseUri = new Uri("https://events.example.test"),
            TenantHostname = "*.events.example.test",
            AdminHostname = "admin.events.example.test",
            TargetServerUuid = "server-uuid",
            ExistingProjectUuid = "shared-project",
            ResourceProfile = EventResourceProfile.Standard,
            KeycloakMode = EventKeycloakMode.External,
            ExternalKeycloakEndpoint = new Uri("https://identity.example.test"),
            ExternalKeycloakRealm = "ISLAMU",
            StorageMode = EventStorageMode.LocalPersistent,
            EmailMode = EventEmailMode.Disabled,
            BackupProfile = EventBackupProfile.Standard7Days,
            LocationPrivacyErasureDurabilityMode = locationPrivacyErasureDurabilityMode,
            Secrets = new EventSecretReferencesRequest
            {
                DatabaseCredentials = "secret://database/primary",
                SetupToken = "secret://setup/token",
                KeycloakClientSecret = "secret://keycloak/client"
            }
        };

    private sealed record SerializationPayload(
        string DisplayName,
        SerializationState State,
        string? OptionalNote);

    private enum SerializationState
    {
        ReadyForReview
    }
}
