// ABOUTME: Carries a one-time subject-bound bootstrap proof through MediatR.
// ABOUTME: Keeps plaintext proof memory internal and redacts command stringification.

using Event.ControlPlane.Application.Authorization;
using MediatR;

namespace Event.ControlPlane.Application.Features.Initialization;

public sealed class ClaimFirstOwnerCommand(ReadOnlyMemory<char> proof)
    : IRequest<BootstrapClaimResult>, IAuthorizedRequest
{
    internal ReadOnlyMemory<char> Proof { get; } = proof;

    public override string ToString() => nameof(ClaimFirstOwnerCommand);
}
