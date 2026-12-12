// ABOUTME: Defines the MediatR query for the current operator authority projection.
// ABOUTME: Keeps controller dispatch independent from current-actor implementation details.

using ControlPlane.Application.Authorization;
using MediatR;

namespace ControlPlane.Application.Features.OperatorAuthority;

public sealed record GetOperatorAuthorityQuery
    : IRequest<OperatorAuthorityView>, IAuthorizedRequest;
