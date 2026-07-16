// ABOUTME: Defines the initialization-state HAL resource and its one-time mutation affordances.
// ABOUTME: Emits bootstrap actions only while the irreversible initialization ceremony is open.

using System.Text.Json.Serialization;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.Application.Authorization;

namespace Event.ControlPlane.API.Initialization;

public sealed record ControlPlaneInitializationResource(
    bool IsOpen,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static ControlPlaneInitializationResource From(bool isOpen)
    {
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new("/api/initialization", HttpMethods.Get)
        };
        if (isOpen)
        {
            var facts = new CerbosResourceFacts(Status: "open");
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.IssueBootstrapProof,
                "/api/initialization/proof",
                HttpMethods.Post,
                "control_plane_initialization",
                resourceFacts: facts);
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.ClaimFirstOwner,
                "/api/initialization/owner",
                HttpMethods.Post,
                "control_plane_initialization",
                resourceFacts: facts);
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.RotateBootstrapSecret,
                "/api/initialization/secret",
                HttpMethods.Post,
                "control_plane_initialization",
                resourceFacts: facts);
        }

        return new ControlPlaneInitializationResource(isOpen, links);
    }
}
