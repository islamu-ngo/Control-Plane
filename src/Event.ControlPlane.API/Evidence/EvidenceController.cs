// ABOUTME: Exposes a human-only bounded operational-evidence export through MVC.
// ABOUTME: Delegates redaction, deterministic ordering, and NDJSON streaming to shared layers.

using Asp.Versioning;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Features.Evidence;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Event.ControlPlane.API.Evidence;

[ApiController]
[ApiVersionNeutral]
[Route("api/evidence")]
[Authorize(Policy = ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)]
[Tags("Evidence")]
public sealed class EvidenceController(ISender sender) : ControllerBase
{
    [HttpGet("export", Name = "ExportOperationalEvidence")]
    [EnableRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)]
    [RequestTimeout(ControlPlaneApiPlatformExtensions.EvidenceExportTimeoutPolicy)]
    [EndpointSummary("Exports bounded attributed operational evidence as NDJSON")]
    [EndpointDescription("")]
    [ProducesResponseType(typeof(void), StatusCodes.Status200OK, "application/x-ndjson")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(MvcProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<ActionResult> Export(
        [FromQuery, BindRequired] DateTimeOffset from,
        [FromQuery, BindRequired] DateTimeOffset to,
        [FromQuery] Guid? customerAccountId,
        [FromQuery] Guid? deploymentId,
        [FromQuery] string? resourceType,
        [FromQuery] string? resourceId,
        [FromQuery] int? maximumCount,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ExportOperationalEvidenceQuery(
                from,
                to,
                customerAccountId,
                deploymentId,
                resourceType,
                resourceId,
                maximumCount ?? 500),
            cancellationToken);
        return result.ToActionResult(value => new OperationalEvidenceNdjsonResult(
            value,
            $"control-plane-evidence-{from:yyyyMMdd}-{to:yyyyMMdd}.ndjson"));
    }
}
