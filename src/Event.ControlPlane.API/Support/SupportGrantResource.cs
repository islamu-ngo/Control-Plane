// ABOUTME: Defines the redacted support-grant HAL representation returned by the API.
// ABOUTME: Advertises revoke only when the Application state permits that transition.

using System.Text.Json.Serialization;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Features.Support;
using Event.ControlPlane.Domain.Support;

namespace Event.ControlPlane.API.Support;

public sealed record SupportGrantResource(
    Guid Id,
    Guid PartnerAccountId,
    Guid CustomerAccountId,
    Guid ManagedEventInstanceId,
    string CreatedByActorId,
    string TicketReference,
    string Reason,
    SupportAccessMode AccessMode,
    IReadOnlyList<SupportGrantAction> Actions,
    SupportGrantStatus Status,
    bool CanRevoke,
    DateTimeOffset StartsAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset? RevokedAt,
    DateTimeOffset? ExpiredAt,
    string? RevokedByActorId,
    string? RevocationReason,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static IReadOnlyDictionary<string, ControlPlaneHalLink> CollectionLinks()
    {
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new("/api/support-grants", HttpMethods.Get)
        };
        ControlPlaneMutationRelations.Add(
            links,
            ControlPlaneMutationRelations.Create,
            "/api/support-grants",
            HttpMethods.Post,
            "support_grant");
        return links;
    }

    public static SupportGrantResource From(SupportGrantView grant)
    {
        var root = $"/api/support-grants/{grant.Id:D}";
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new(root, HttpMethods.Get)
        };
        if (grant.CanRevoke)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.Revoke,
                $"{root}/revoke",
                HttpMethods.Post,
                "support_grant",
                resourceFacts: new CerbosResourceFacts(
                    grant.Id,
                    grant.PartnerAccountId,
                    grant.CustomerAccountId,
                    Status: grant.Status.ToString()));
        }

        return new(
            grant.Id,
            grant.PartnerAccountId,
            grant.CustomerAccountId,
            grant.ManagedEventInstanceId,
            grant.CreatedByActorId,
            grant.TicketReference,
            grant.Reason,
            grant.AccessMode,
            grant.Actions,
            grant.Status,
            grant.CanRevoke,
            grant.StartsAt,
            grant.ExpiresAt,
            grant.CreatedAt,
            grant.RevokedAt,
            grant.ExpiredAt,
            grant.RevokedByActorId,
            grant.RevocationReason,
            links);
    }
}
