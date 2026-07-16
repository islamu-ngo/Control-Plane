// ABOUTME: Defines the write-only transport contract for rotating a Coolify credential.
// ABOUTME: Redacts credential material from diagnostic string representations.

using Event.ControlPlane.Domain.Infrastructure;

namespace Event.ControlPlane.API.Infrastructure;

public sealed class RotateCoolifyCredentialRequest
{
    public required IReadOnlyList<CoolifyTokenPermission> TokenPermissions { get; init; }
    public required string Credential { get; init; }

    public override string ToString() =>
        $"{nameof(RotateCoolifyCredentialRequest)} {{ Credential = [REDACTED] }}";
}
