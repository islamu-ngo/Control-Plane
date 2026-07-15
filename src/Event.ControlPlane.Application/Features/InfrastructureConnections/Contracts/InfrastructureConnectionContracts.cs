// ABOUTME: Defines the normalized secret-safe operator-facing Coolify connection projection.
// ABOUTME: Keeps plaintext credential memory write-only and omits opaque references from all results.

using Event.ControlPlane.Domain.Infrastructure;

namespace Event.ControlPlane.Application.Features.InfrastructureConnections;

public sealed record InfrastructureConnectionView(
    Guid Id,
    Uri Endpoint,
    string TeamReference,
    InfrastructureConnectionStatus Status,
    DateTimeOffset? LastValidatedAt,
    DateTimeOffset? LastSuccessfulValidationAt,
    bool? LastValidationSucceeded,
    string? LastValidationErrorCode,
    string? ProviderVersion,
    int? CapabilitySnapshotVersion,
    DateTimeOffset? CapabilitySnapshotObservedAt,
    IReadOnlyList<CoolifyTokenPermission> DeclaredTokenPermissions,
    IReadOnlyList<string> Capabilities,
    DateTimeOffset UpdatedAt)
{
    internal static InfrastructureConnectionView From(InfrastructureConnection connection) =>
        new(
            connection.Id,
            connection.Endpoint,
            connection.TeamReference,
            connection.Status,
            connection.LastValidatedAt,
            connection.LastSuccessfulValidationAt,
            connection.LastValidationSucceeded,
            connection.LastValidationErrorCode,
            connection.ProviderVersion,
            connection.CapabilitySnapshotVersion,
            connection.CapabilitySnapshotObservedAt,
            [.. connection.DeclaredTokenPermissions],
            [.. connection.Capabilities],
            connection.UpdatedAt);
}
