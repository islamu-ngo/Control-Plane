// ABOUTME: Defines the paginated fleet rows, summary, and truncation response.
// ABOUTME: Preserves the existing fleet operations response contract.

namespace Event.ControlPlane.Application.Features.Fleet;

public sealed record FleetOperationsView(
    IReadOnlyList<FleetInstanceView> Items,
    FleetSummaryView Summary,
    int PageNumber,
    int PageSize,
    long TotalCount,
    long TotalPages,
    bool IsTruncated);
