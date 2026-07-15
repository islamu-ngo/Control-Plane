// ABOUTME: Exposes the private operator authority projection used by the server-side Blazor host.
// ABOUTME: Returns only normalized authorization state and never echoes bearer tokens or provider payloads.

using Event.ControlPlane.API.Platform;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Domain.Accounts;
using Microsoft.AspNetCore.Mvc;

namespace Event.ControlPlane.API.Authentication;

public static class OperatorAuthorityEndpointExtensions
{
    public static WebApplication MapOperatorAuthorityEndpoint(this WebApplication app)
    {
        app.MapGet("/api/operator/authority", ([FromServices] ICurrentActor actor) => TypedResults.Ok(
                new OperatorAuthorityResponse(
                    actor.Roles.Contains(nameof(OperatorRole.Owner))
                    || actor.Roles.Contains(nameof(OperatorRole.Administrator)),
                    [],
                    [])))
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("GetOperatorAuthority")
            .WithTags("Operators")
            .WithSummary("Gets the authenticated operator authority projection")
            .WithDescription("Returns normalized server-verified authority without identity-provider payloads.")
            .Produces<OperatorAuthorityResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);
        return app;
    }
}

public sealed record OperatorAuthorityResponse(
    bool IsInstanceAdmin,
    IReadOnlyList<Guid> AdminTenantIds,
    IReadOnlyList<Guid> AdminOrganizationIds);
