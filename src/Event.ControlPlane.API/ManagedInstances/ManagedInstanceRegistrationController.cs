// ABOUTME: Completes managed Event registration through challenge-authenticated MVC transport.
// ABOUTME: Keeps the route anonymous to JWT auth while attaching the registration security metadata.

using Asp.Versioning;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.OpenApi;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Event.ControlPlane.API.ManagedInstances;

[ApiController]
[ApiVersionNeutral]
[Route("api/managed-event-instances")]
[RequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy)]
[Tags("Managed Event Instances")]
public sealed class ManagedInstanceRegistrationController(ISender sender) : ControllerBase
{
    [HttpPost("{managedEventInstanceId:guid}/registration", Name = "CompleteManagedInstanceRegistration")]
    [AllowAnonymous]
    [RegistrationChallengeAuthentication]
    [EndpointSummary("Completes one retry-safe managed Event registration attempt")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(ManagedInstanceRegistrationAcknowledgementResource), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.RegistrationRatePolicy)]
    [ControlPlaneMutationRelationMetadata(ControlPlaneMutationRelations.CompleteRegistration, "POST")]
    public async Task<ActionResult> Complete(
        Guid managedEventInstanceId,
        [FromHeader(Name = ManagedInstanceRegistrationHeaders.Challenge), BindRequired] string registrationToken,
        [FromBody] CompleteManagedInstanceRegistrationRequest request,
        CancellationToken cancellationToken)
    {
        if (managedEventInstanceId != request.ManagedInstanceId)
        {
            return BadRequest(new MvcProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Managed instance identifier mismatch",
                Type = "urn:event-control-plane:problem:managed_instance_id_mismatch",
                Detail = "The route and request managed instance identifiers must match.",
                Extensions = { ["code"] = "managed_instance_id_mismatch" }
            });
        }

        var result = await sender.Send(request.ToCommand(registrationToken), cancellationToken);
        return result.ToActionResult(value => TypedResults.Ok(
            ManagedInstanceRegistrationAcknowledgementResource.From(value)));
    }
}

public static class ManagedInstanceRegistrationHeaders
{
    public const string Challenge = "X-Registration-Challenge";
}

[AttributeUsage(AttributeTargets.Method)]
internal sealed class RegistrationChallengeAuthenticationAttribute : Attribute, IActionModelConvention
{
    public void Apply(ActionModel action)
    {
        foreach (SelectorModel selector in action.Selectors)
        {
            selector.EndpointMetadata.Add(new RegistrationChallengeAuthenticationMetadata());
        }
    }
}
