// ABOUTME: Exposes a human-only bounded NDJSON download of attributed operational evidence.
// ABOUTME: Delegates redaction and deterministic ordering to the Application export query.

using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Features.Evidence;
using MediatR;

namespace Event.ControlPlane.API.Evidence;

public static class EvidenceEndpointExtensions
{
    public static WebApplication MapEvidenceEndpoints(this WebApplication app)
    {
        app.MapGet("/api/evidence/export", async (
                DateTimeOffset from,
                DateTimeOffset to,
                Guid? customerAccountId,
                Guid? deploymentId,
                string? resourceType,
                string? resourceId,
                int? maximumCount,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(new ExportOperationalEvidenceQuery(
                    from,
                    to,
                    customerAccountId,
                    deploymentId,
                    resourceType,
                    resourceId,
                    maximumCount ?? 500), cancellationToken);
                return result.ToHttpResult(value => new OperationalEvidenceNdjsonResult(
                    value,
                    $"control-plane-evidence-{from:yyyyMMdd}-{to:yyyyMMdd}.ndjson"));
            })
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithTags("Evidence")
            .WithName("ExportOperationalEvidence")
            .WithSummary("Exports bounded attributed operational evidence as NDJSON")
            .Produces(StatusCodes.Status200OK, contentType: "application/x-ndjson")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        return app;
    }
}

internal sealed class OperationalEvidenceNdjsonResult(
    OperationalEvidenceExportView export,
    string fileName) : IResult
{
    public async Task ExecuteAsync(HttpContext httpContext)
    {
        httpContext.Response.StatusCode = StatusCodes.Status200OK;
        httpContext.Response.ContentType = "application/x-ndjson";
        httpContext.Response.ContentLength = export.ByteCount;
        httpContext.Response.Headers.ContentDisposition = $"attachment; filename=\"{fileName}\"";
        httpContext.Response.Headers["X-Evidence-Record-Count"] = export.RecordCount.ToString(
            System.Globalization.CultureInfo.InvariantCulture);
        httpContext.Response.Headers["X-Evidence-Byte-Count"] = export.ByteCount.ToString(
            System.Globalization.CultureInfo.InvariantCulture);
        httpContext.Response.Headers["X-Evidence-Truncated"] = export.IsTruncated ? "true" : "false";
        httpContext.Response.Headers["X-Evidence-Max-Records"] = "1000";
        httpContext.Response.Headers["X-Evidence-Max-Bytes"] = "1048576";
        foreach (var line in export.Lines)
        {
            await httpContext.Response.Body.WriteAsync(line, httpContext.RequestAborted);
        }
    }
}
