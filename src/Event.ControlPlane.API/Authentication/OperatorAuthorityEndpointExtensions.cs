// ABOUTME: Exposes the private operator authority projection used by the server-side Blazor host.
// ABOUTME: Returns only normalized authorization state and never echoes bearer tokens or provider payloads.

using Event.ControlPlane.API.Platform;

namespace Event.ControlPlane.API.Authentication;

public static class OperatorAuthorityEndpointExtensions
{
    private const string OperatorRole = "control-plane-operator";

    public static WebApplication MapOperatorAuthorityEndpoint(this WebApplication app)
    {
        app.MapGet("/api/operator/authority", (HttpContext context) => TypedResults.Ok(
                new OperatorAuthorityResponse(
                    context.User.IsInRole(OperatorRole),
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
