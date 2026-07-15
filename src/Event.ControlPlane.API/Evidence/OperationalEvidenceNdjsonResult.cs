// ABOUTME: Streams a bounded operational-evidence export with the established NDJSON download contract.
// ABOUTME: Preserves deterministic line writes, cancellation, length, truncation, and attachment headers.

using Event.ControlPlane.Application.Features.Evidence;

namespace Event.ControlPlane.API.Evidence;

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
