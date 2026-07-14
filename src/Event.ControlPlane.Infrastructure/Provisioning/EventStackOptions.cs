// ABOUTME: Defines the fixed approved container image repositories used to materialize Event releases.
// ABOUTME: Keeps image selection deployment-owned while specifications provide only an approved version tag.

namespace Event.ControlPlane.Infrastructure.Provisioning;

public sealed class EventStackOptions
{
    public const string SectionName = "EventStack";

    public string ApiImageRepository { get; set; } = "ghcr.io/islamu-ngo/islamu-event-api";
    public string BlazorImageRepository { get; set; } = "ghcr.io/islamu-ngo/islamu-event-ui";
    public string MigrationImageRepository { get; set; } = "ghcr.io/islamu-ngo/islamu-event-migration";
    public string ControlPlanePublicUrl { get; set; } = "http://localhost:7101/";
}
