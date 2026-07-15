// ABOUTME: Exposes short-lived Svix portal access as the sole webhook management surface.
// ABOUTME: Applies partner ownership, no-store responses, RFC7807, bounded policies, and HAL authorization.

using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Webhooks;
using MediatR;

namespace Event.ControlPlane.API.Onboarding;

public static class WebhookPortalEndpointExtensions
{
    public static WebApplication MapWebhookPortalEndpoints(this WebApplication app)
    {
        var webhooks = app.MapGroup("/api/webhooks")
            .AddEndpointFilter<ControlPlaneHalAuthorizationFilter>()
            .WithTags("Outbound Webhooks");

        webhooks.MapPost("/portal-access", async (
                ISender sender,
                HttpContext httpContext,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new CreateWebhookPortalAccessCommand(),
                    cancellationToken);
                httpContext.Response.Headers.CacheControl = "no-store";
                httpContext.Response.Headers.Pragma = "no-cache";
                return result.ToHttpResult(value => TypedResults.Ok(
                    new WebhookPortalAccessResource(value.Url, value.ExpiresAt)));
            })
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.ManageWebhooks, HttpMethods.Post)
            .WithName("CreateWebhookPortalAccess")
            .WithSummary("Creates short-lived owner-scoped Svix App Portal access")
            .Produces<WebhookPortalAccessResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        return app;
    }
}

public sealed record WebhookPortalAccessResource(Uri Url, DateTimeOffset ExpiresAt);
