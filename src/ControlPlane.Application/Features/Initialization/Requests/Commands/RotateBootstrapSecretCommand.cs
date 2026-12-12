// ABOUTME: Carries current and replacement deployment secrets through MediatR for rotation.
// ABOUTME: Keeps plaintext secret memory internal and redacts command stringification.

using ControlPlane.Application.Authorization;
using MediatR;

namespace ControlPlane.Application.Features.Initialization;

public sealed class RotateBootstrapSecretCommand(
    ReadOnlyMemory<char> currentSecret,
    ReadOnlyMemory<char> replacementSecret)
    : IRequest<BootstrapSecretRotationStatus>, IAuthorizedRequest
{
    internal ReadOnlyMemory<char> CurrentSecret { get; } = currentSecret;
    internal ReadOnlyMemory<char> ReplacementSecret { get; } = replacementSecret;

    public override string ToString() => nameof(RotateBootstrapSecretCommand);
}
