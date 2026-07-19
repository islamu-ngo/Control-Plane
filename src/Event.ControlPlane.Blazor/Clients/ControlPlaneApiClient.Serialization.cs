// ABOUTME: Aligns the generated private API client with the server's strict string-enum contract.
// ABOUTME: Rejects numeric enum values and applies the API's canonical camel-case enum naming.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Event.ControlPlane.Blazor.Api;

public partial class ControlPlaneApiClient
{
    static partial void UpdateJsonSerializerSettings(JsonSerializerOptions settings)
    {
        settings.AllowDuplicateProperties = false;
        settings.Converters.Add(new JsonStringEnumConverter(
            JsonNamingPolicy.CamelCase,
            allowIntegerValues: false));
    }
}
