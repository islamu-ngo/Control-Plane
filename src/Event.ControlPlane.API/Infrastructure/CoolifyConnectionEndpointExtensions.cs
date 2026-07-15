// ABOUTME: Exposes authenticated Coolify connection create, validate, rotate, disable, and revoke commands.
// ABOUTME: Keeps submitted credentials write-only and returns only redacted connection state projections.

using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Features.InfrastructureConnections;
using Event.ControlPlane.Domain.Infrastructure;
using MediatR;

namespace Event.ControlPlane.API.Infrastructure;

public static class CoolifyConnectionEndpointExtensions
{
    public static WebApplication MapCoolifyConnectionEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/infrastructure-connections/coolify")
            .AddEndpointFilter<ControlPlaneHalAuthorizationFilter>()
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithTags("Infrastructure Connections");

        group.MapPost("/", async (
                CreateCoolifyConnectionRequest request,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new CreateCoolifyConnectionCommand(
                        request.Endpoint,
                        request.TeamReference,
                        request.TokenPermissions,
                        request.Credential.AsMemory()),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Created(
                    $"/api/infrastructure-connections/coolify/{value.Id}",
                    CoolifyConnectionResource.From(value)));
            })
            .WithMutationRelation(ControlPlaneMutationRelations.Create, HttpMethods.Post)
            .WithName("CreateCoolifyConnection")
            .WithSummary("Creates and validates a Coolify connection")
            .Produces<CoolifyConnectionResource>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/{connectionId:guid}/validate", async (
                Guid connectionId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new ValidateCoolifyConnectionCommand(connectionId),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    CoolifyConnectionResource.From(value)));
            })
            .WithMutationRelation(ControlPlaneMutationRelations.Validate, HttpMethods.Post)
            .WithName("ValidateCoolifyConnection")
            .WithSummary("Validates a Coolify connection")
            .Produces<CoolifyConnectionResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/{connectionId:guid}/rotate-credential", async (
                Guid connectionId,
                RotateCoolifyCredentialRequest request,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new RotateCoolifyCredentialCommand(
                        connectionId,
                        request.TokenPermissions,
                        request.Credential.AsMemory()),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    CoolifyConnectionResource.From(value)));
            })
            .WithMutationRelation(ControlPlaneMutationRelations.RotateCredential, HttpMethods.Post)
            .WithName("RotateCoolifyCredential")
            .WithSummary("Validates and rotates a Coolify credential")
            .Produces<CoolifyConnectionResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/{connectionId:guid}/disable", async (
                Guid connectionId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new DisableCoolifyConnectionCommand(connectionId),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    CoolifyConnectionResource.From(value)));
            })
            .WithMutationRelation(ControlPlaneMutationRelations.Disable, HttpMethods.Post)
            .WithName("DisableCoolifyConnection")
            .WithSummary("Disables a Coolify connection")
            .Produces<CoolifyConnectionResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/{connectionId:guid}/revoke", async (
                Guid connectionId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new RevokeCoolifyConnectionCommand(connectionId),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    CoolifyConnectionResource.From(value)));
            })
            .WithMutationRelation(ControlPlaneMutationRelations.Revoke, HttpMethods.Post)
            .WithName("RevokeCoolifyConnection")
            .WithSummary("Revokes a Coolify connection and deletes its stored credential")
            .Produces<CoolifyConnectionResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        return app;
    }
}

public sealed class CreateCoolifyConnectionRequest
{
    public required Uri Endpoint { get; init; }
    public required string TeamReference { get; init; }
    public required IReadOnlyList<CoolifyTokenPermission> TokenPermissions { get; init; }
    public required string Credential { get; init; }

    public override string ToString() =>
        $"{nameof(CreateCoolifyConnectionRequest)} {{ Credential = [REDACTED] }}";
}

public sealed class RotateCoolifyCredentialRequest
{
    public required IReadOnlyList<CoolifyTokenPermission> TokenPermissions { get; init; }
    public required string Credential { get; init; }

    public override string ToString() =>
        $"{nameof(RotateCoolifyCredentialRequest)} {{ Credential = [REDACTED] }}";
}
