// ABOUTME: Defines the authorized request for optional partner bootstrap context.
// ABOUTME: Preserves the context response used before an account exists.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using MediatR;

namespace Event.ControlPlane.Application.Features.Partners;

public sealed record GetPartnerAccountContextQuery
    : IRequest<CommandResult<PartnerAccountContextView>>, IAuthorizedRequest;
