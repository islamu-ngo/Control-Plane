// ABOUTME: Builds the active partner context with read links and candidate mutation affordances.
// ABOUTME: Emits bootstrap only in Development and delegates mutation decisions to centralized HAL authorization.

using System.Text.Json.Serialization;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Features.Partners;

namespace Event.ControlPlane.API.Partners;

public sealed record PartnerAccountContextResource(
    PartnerAccountView? Partner,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static PartnerAccountContextResource From(
        PartnerAccountContextView context,
        bool developmentBootstrapEnabled)
    {
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new("/api/partners", "GET")
        };
        if (context.Partner is null)
        {
            if (developmentBootstrapEnabled)
            {
                ControlPlaneMutationRelations.Add(
                    links,
                    ControlPlaneMutationRelations.Bootstrap,
                    "/api/partners/bootstrap",
                    HttpMethods.Post,
                    "partner_account");
            }
        }
        else
        {
            links["current"] = new("/api/partners/current", "GET");
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.UpdateCapacity,
                "/api/partners/capacity-policy",
                HttpMethods.Post,
                "partner_account",
                resourceFacts: new CerbosResourceFacts(
                    PartnerAccountId: context.Partner.Id));
        }
        return new PartnerAccountContextResource(context.Partner, links);
    }
}
