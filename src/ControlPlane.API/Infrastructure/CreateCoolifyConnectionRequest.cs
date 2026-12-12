// ABOUTME: Defines the write-only transport contract for creating a Coolify connection.
// ABOUTME: Redacts credential material from diagnostic string representations.

using ControlPlane.Domain.Infrastructure;

namespace ControlPlane.API.Infrastructure;

public sealed class CreateCoolifyConnectionRequest
{
    public required Uri Endpoint { get; init; }
    public required string TeamReference { get; init; }
    public required IReadOnlyList<CoolifyTokenPermission> TokenPermissions { get; init; }
    public required string Credential { get; init; }

    public override string ToString() =>
        $"{nameof(CreateCoolifyConnectionRequest)} {{ Credential = [REDACTED] }}";
}
