// ABOUTME: Defines secret-safe Coolify connection mutation requests for the infrastructure feature.
// ABOUTME: Keeps plaintext credential memory write-only and preserves authorization request metadata.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Domain.Infrastructure;
using MediatR;

namespace Event.ControlPlane.Application.Features.InfrastructureConnections;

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
