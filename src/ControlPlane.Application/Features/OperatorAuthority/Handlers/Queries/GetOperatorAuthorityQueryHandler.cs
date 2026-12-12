// ABOUTME: Projects fixed Control Plane roles into the normalized operator authority view.
// ABOUTME: Keeps tenant and organization authority empty until those scopes are implemented server-side.

using ControlPlane.Application.Abstractions;
using ControlPlane.Domain.Accounts;
using MediatR;

namespace ControlPlane.Application.Features.OperatorAuthority;

public sealed class GetOperatorAuthorityQueryHandler(ICurrentActor currentActor)
    : IRequestHandler<GetOperatorAuthorityQuery, OperatorAuthorityView>
{
    public Task<OperatorAuthorityView> Handle(
        GetOperatorAuthorityQuery request,
        CancellationToken cancellationToken) =>
        Task.FromResult(new OperatorAuthorityView(
            currentActor.Roles.Contains(nameof(OperatorRole.Owner))
            || currentActor.Roles.Contains(nameof(OperatorRole.Administrator)),
            [],
            []));
}
