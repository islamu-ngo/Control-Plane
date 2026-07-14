// ABOUTME: Defines secret-safe Coolify connection commands and their normalized operator-facing projection.
// ABOUTME: Keeps plaintext credential memory write-only and omits opaque references from all results.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Domain.Infrastructure;
using MediatR;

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

public sealed class CreateCoolifyConnectionCommand(
    Uri endpoint,
    string teamReference,
    IReadOnlyList<CoolifyTokenPermission> tokenPermissions,
    ReadOnlyMemory<char> credential)
    : IRequest<CommandResult<InfrastructureConnectionView>>, IAuthorizedRequest
{
    public Uri Endpoint { get; } = endpoint;
    public string TeamReference { get; } = teamReference;
    public IReadOnlyList<CoolifyTokenPermission> TokenPermissions { get; } = tokenPermissions;
    internal ReadOnlyMemory<char> Credential { get; } = credential;

    public override string ToString() =>
        $"{nameof(CreateCoolifyConnectionCommand)} {{ Credential = [REDACTED] }}";
}

public sealed record ValidateCoolifyConnectionCommand(Guid ConnectionId)
    : IRequest<CommandResult<InfrastructureConnectionView>>, IAuthorizedRequest;

public sealed class RotateCoolifyCredentialCommand(
    Guid connectionId,
    IReadOnlyList<CoolifyTokenPermission> tokenPermissions,
    ReadOnlyMemory<char> credential)
    : IRequest<CommandResult<InfrastructureConnectionView>>, IAuthorizedRequest
{
    public Guid ConnectionId { get; } = connectionId;
    public IReadOnlyList<CoolifyTokenPermission> TokenPermissions { get; } = tokenPermissions;
    internal ReadOnlyMemory<char> Credential { get; } = credential;

    public override string ToString() =>
        $"{nameof(RotateCoolifyCredentialCommand)} {{ Credential = [REDACTED] }}";
}

public sealed record DisableCoolifyConnectionCommand(Guid ConnectionId)
    : IRequest<CommandResult<InfrastructureConnectionView>>, IAuthorizedRequest;

public sealed record RevokeCoolifyConnectionCommand(Guid ConnectionId)
    : IRequest<CommandResult<InfrastructureConnectionView>>, IAuthorizedRequest;
