// ABOUTME: Shapes the fleet projection with summary, paging metadata, and stable HAL read links.
// ABOUTME: Preserves the existing response contract while leaving mutations to centralized authorization.

using System.Text.Json.Serialization;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.Application.Features.Fleet;

namespace Event.ControlPlane.API.Fleet;

public sealed record FleetOperationsResource(
    IReadOnlyList<FleetInstanceView> Items,
    FleetSummaryView Summary,
    int PageNumber,
    int PageSize,
    long TotalCount,
    long TotalPages,
    bool IsTruncated,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static FleetOperationsResource From(FleetOperationsView view) =>
        new(
            view.Items,
            view.Summary,
            view.PageNumber,
            view.PageSize,
            view.TotalCount,
            view.TotalPages,
            view.IsTruncated,
            new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
            {
                ["self"] = new("/api/fleet", "GET"),
                ["customers"] = new("/api/customers", "GET")
            });
}
