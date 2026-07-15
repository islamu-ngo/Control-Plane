// ABOUTME: Exposes human-only governed support-grant administration for exact managed instances.
// ABOUTME: Returns state-derived HAL without impersonation, secret access, or generic provider authority.

using System.Text.Json.Serialization;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Support;
using Event.ControlPlane.Domain.Support;
using MediatR;

namespace Event.ControlPlane.API.Support;

public static class SupportGrantEndpointExtensions
{
    public const string HeaderName = "X-Support-Grant-ID";

    public static WebApplication MapSupportGrantEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/support-grants")
            .AddEndpointFilter<ControlPlaneHalAuthorizationFilter>()
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)
            .WithTags("Support Grants");

        group.MapPost("", async (
                CreateSupportGrantRequest request,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(request.ToCommand(), cancellationToken);
                return result.ToHttpResult(value => TypedResults.Created(
                    $"/api/support-grants/{value.Id:D}",
                    SupportGrantResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Create, HttpMethods.Post)
            .WithName("CreateSupportGrant")
            .WithSummary("Creates one time-bounded managed-instance support grant")
            .Produces<SupportGrantResource>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapGet("", async (
                Guid? managedEventInstanceId,
                int? pageNumber,
                int? pageSize,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new ListSupportGrantsQuery(
                        managedEventInstanceId,
                        pageNumber ?? PageRequest.DefaultPageNumber,
                        pageSize ?? PageRequest.DefaultPageSize),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    ControlPlanePagedResource<SupportGrantResource>.From(
                        value,
                        SupportGrantResource.From,
                        CollectionLinks())));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("ListSupportGrants")
            .WithSummary("Lists bounded support grants owned by the active partner")
            .Produces<ControlPlanePagedResource<SupportGrantResource>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapGet("/{supportGrantId:guid}", async (
                Guid supportGrantId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new GetSupportGrantQuery(supportGrantId),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(SupportGrantResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("GetSupportGrant")
            .WithSummary("Gets one support grant owned by the active partner")
            .Produces<SupportGrantResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/{supportGrantId:guid}/revoke", async (
                Guid supportGrantId,
                RevokeSupportGrantRequest request,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new RevokeSupportGrantCommand(supportGrantId, request.Reason),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(SupportGrantResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Revoke, HttpMethods.Post)
            .WithName("RevokeSupportGrant")
            .WithSummary("Revokes one active support grant")
            .Produces<SupportGrantResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        return app;
    }

    private static IReadOnlyDictionary<string, ControlPlaneHalLink> CollectionLinks()
    {
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new("/api/support-grants", "GET")
        };
        ControlPlaneMutationRelations.Add(
            links,
            ControlPlaneMutationRelations.Create,
            "/api/support-grants",
            HttpMethods.Post,
            "support_grant");
        return links;
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreateSupportGrantRequest
{
    public required Guid CustomerAccountId { get; init; }
    public required Guid ManagedEventInstanceId { get; init; }
    public required string TicketReference { get; init; }
    public required string Reason { get; init; }
    public required SupportAccessMode AccessMode { get; init; }
    public required IReadOnlyList<SupportGrantAction> Actions { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }

    internal CreateSupportGrantCommand ToCommand() =>
        new(
            CustomerAccountId,
            ManagedEventInstanceId,
            TicketReference,
            Reason,
            AccessMode,
            Actions,
            ExpiresAt);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class RevokeSupportGrantRequest
{
    public required string Reason { get; init; }
}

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
    public static SupportGrantResource From(SupportGrantView grant)
    {
        var root = $"/api/support-grants/{grant.Id:D}";
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new(root, "GET")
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
