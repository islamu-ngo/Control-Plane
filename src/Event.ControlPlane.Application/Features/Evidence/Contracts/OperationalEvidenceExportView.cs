// ABOUTME: Defines the bounded NDJSON evidence export returned to the API.
// ABOUTME: Carries encoded lines, counts, and truncation state without provider secrets.

namespace Event.ControlPlane.Application.Features.Evidence;

public sealed record OperationalEvidenceExportView(
    IReadOnlyList<byte[]> Lines,
    int RecordCount,
    int ByteCount,
    bool IsTruncated);
