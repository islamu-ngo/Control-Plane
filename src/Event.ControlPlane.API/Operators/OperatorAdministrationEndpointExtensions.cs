// ABOUTME: Exposes Pending self-observation and Owner-only operator administration with HAL actions.
// ABOUTME: Accepts fixed roles and expected revisions without exposing identity-provider payloads.

using System.Text.Json.Serialization;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Operators;
using Event.ControlPlane.Domain.Accounts;
using MediatR;

namespace Event.ControlPlane.API.Operators;

public static class OperatorAdministrationEndpointExtensions
{
    public static WebApplication MapOperatorAdministrationEndpoints(this WebApplication app)
    {
        app.MapGet("/api/operators/me", async (
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(new GetCurrentOperatorQuery(), cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    OperatorResource.From(value, "/api/operators/me")));
            })
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.HumanEnrollmentPolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("GetCurrentOperatorEnrollment")
            .WithTags("Operators")
            .WithSummary("Gets the authenticated subject's operator enrollment")
            .Produces<OperatorResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        var group = app.MapGroup("/api/operators")
            .AddEndpointFilter<ControlPlaneHalAuthorizationFilter>()
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)
            .WithTags("Operators");

        group.MapGet("", async (
                int? pageNumber,
                int? pageSize,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new ListOperatorAccountsQuery(
                        pageNumber ?? PageRequest.DefaultPageNumber,
                        pageSize ?? PageRequest.DefaultPageSize),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    ControlPlanePagedResource<OperatorResource>.From(
                        value,
                        OperatorResource.From,
                        new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
                        {
                            ["self"] = new("/api/operators", HttpMethods.Get)
                        })));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("ListOperatorAccounts")
            .WithSummary("Lists bounded operator enrollments for Owner administration")
            .Produces<ControlPlanePagedResource<OperatorResource>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapGet("/{operatorAccountId:guid}", async (
                Guid operatorAccountId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new GetOperatorAccountQuery(operatorAccountId),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(OperatorResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("GetOperatorAccount")
            .WithSummary("Gets one operator enrollment for Owner administration")
            .Produces<OperatorResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/{operatorAccountId:guid}/activate", async (
                Guid operatorAccountId,
                ActivateOperatorRequest request,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new ActivateOperatorCommand(
                        operatorAccountId,
                        request.ExpectedRevision,
                        request.Roles),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(OperatorResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Activate, HttpMethods.Post)
            .WithName("ActivateOperator")
            .WithSummary("Activates one Pending operator with fixed application roles")
            .Produces<OperatorResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/{operatorAccountId:guid}/enable", (
                Guid operatorAccountId,
                OperatorRevisionRequest request,
                ISender sender,
                CancellationToken cancellationToken) =>
            MutateAsync(
                sender,
                new EnableOperatorCommand(operatorAccountId, request.ExpectedRevision),
                cancellationToken))
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Enable, HttpMethods.Post)
            .WithName("EnableOperator")
            .WithSummary("Enables one Disabled operator")
            .Produces<OperatorResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/{operatorAccountId:guid}/disable", (
                Guid operatorAccountId,
                OperatorRevisionRequest request,
                ISender sender,
                CancellationToken cancellationToken) =>
            MutateAsync(
                sender,
                new DisableOperatorCommand(operatorAccountId, request.ExpectedRevision),
                cancellationToken))
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Disable, HttpMethods.Post)
            .WithName("DisableOperator")
            .WithSummary("Disables one Active operator while preserving the last Owner")
            .Produces<OperatorResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/{operatorAccountId:guid}/roles/{role}/grant", (
                Guid operatorAccountId,
                OperatorRole role,
                OperatorRevisionRequest request,
                ISender sender,
                CancellationToken cancellationToken) =>
            MutateAsync(
                sender,
                new GrantOperatorRoleCommand(operatorAccountId, request.ExpectedRevision, role),
                cancellationToken))
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.GrantRole, HttpMethods.Post)
            .WithName("GrantOperatorRole")
            .WithSummary("Grants one fixed role to an Active operator")
            .Produces<OperatorResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/{operatorAccountId:guid}/roles/{role}/revoke", (
                Guid operatorAccountId,
                OperatorRole role,
                OperatorRevisionRequest request,
                ISender sender,
                CancellationToken cancellationToken) =>
            MutateAsync(
                sender,
                new RevokeOperatorRoleCommand(operatorAccountId, request.ExpectedRevision, role),
                cancellationToken))
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.RevokeRole, HttpMethods.Post)
            .WithName("RevokeOperatorRole")
            .WithSummary("Revokes one fixed role while preserving active and Owner invariants")
            .Produces<OperatorResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        return app;
    }

    private static async Task<IResult> MutateAsync<TCommand>(
        ISender sender,
        TCommand command,
        CancellationToken cancellationToken)
        where TCommand : IRequest<CommandResult<OperatorAccountView>>
    {
        var result = await sender.Send(command, cancellationToken);
        return result.ToHttpResult(value => TypedResults.Ok(OperatorResource.From(value)));
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ActivateOperatorRequest
{
    public required long ExpectedRevision { get; init; }
    public required IReadOnlyList<OperatorRole> Roles { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class OperatorRevisionRequest
{
    public required long ExpectedRevision { get; init; }
}

public sealed record OperatorResource(
    Guid Id,
    string KeycloakSubject,
    OperatorAccountStatus Status,
    IReadOnlyList<OperatorRole> Roles,
    long Revision,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static OperatorResource From(OperatorAccountView account) => From(account, null);

    public static OperatorResource From(OperatorAccountView account, string? selfHref)
    {
        var root = $"/api/operators/{account.Id:D}";
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new(selfHref ?? root, HttpMethods.Get)
        };
        foreach (var action in account.AllowedActions)
        {
            switch (action)
            {
                case OperatorAction.Activate:
                    ControlPlaneMutationRelations.Add(
                        links,
                        ControlPlaneMutationRelations.Activate,
                        $"{root}/activate",
                        HttpMethods.Post,
                        "operator_account",
                        resourceFacts: new CerbosResourceFacts(account.Id, Status: account.Status.ToString()));
                    break;
                case OperatorAction.Enable:
                    ControlPlaneMutationRelations.Add(
                        links,
                        ControlPlaneMutationRelations.Enable,
                        $"{root}/enable",
                        HttpMethods.Post,
                        "operator_account",
                        resourceFacts: new CerbosResourceFacts(account.Id, Status: account.Status.ToString()));
                    break;
                case OperatorAction.Disable:
                    ControlPlaneMutationRelations.Add(
                        links,
                        ControlPlaneMutationRelations.Disable,
                        $"{root}/disable",
                        HttpMethods.Post,
                        "operator_account",
                        resourceFacts: new CerbosResourceFacts(account.Id, Status: account.Status.ToString()));
                    break;
                case OperatorAction.GrantRole:
                    ControlPlaneMutationRelations.Add(
                        links,
                        ControlPlaneMutationRelations.GrantRole,
                        $"{root}/roles/{{role}}/grant",
                        HttpMethods.Post,
                        "operator_account",
                        templated: true,
                        resourceFacts: new CerbosResourceFacts(account.Id, Status: account.Status.ToString()));
                    break;
                case OperatorAction.RevokeRole:
                    ControlPlaneMutationRelations.Add(
                        links,
                        ControlPlaneMutationRelations.RevokeRole,
                        $"{root}/roles/{{role}}/revoke",
                        HttpMethods.Post,
                        "operator_account",
                        templated: true,
                        resourceFacts: new CerbosResourceFacts(account.Id, Status: account.Status.ToString()));
                    break;
                default:
                    throw new InvalidOperationException("The operator action is not registered.");
            }
        }

        return new(
            account.Id,
            account.KeycloakSubject,
            account.Status,
            account.Roles,
            account.Revision,
            account.CreatedAt,
            account.UpdatedAt,
            links);
    }
}
