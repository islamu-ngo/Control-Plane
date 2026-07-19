// ABOUTME: Verifies MVC and Minimal API JSON options expose the same Control Plane wire contract.
// ABOUTME: Locks camel-case properties, strict enums, and global rejection of unknown or duplicate members.

using System.Text.Json;
using System.Text.Json.Serialization;
using Event.ControlPlane.API.Platform;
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

    private sealed record SerializationPayload(
        string DisplayName,
        SerializationState State,
        string? OptionalNote);

    private enum SerializationState
    {
        ReadyForReview
    }
}
