// ABOUTME: Defines the MediatR query for the current operator authority projection.
// ABOUTME: Keeps controller dispatch independent from current-actor implementation details.

using MediatR;

namespace Event.ControlPlane.Application.Features.OperatorAuthority;

public sealed record GetOperatorAuthorityQuery : IRequest<OperatorAuthorityView>;
