// ABOUTME: Defines the authorized request for optional partner bootstrap context.
// ABOUTME: Preserves the context response used before an account exists.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using MediatR;

namespace ControlPlane.Application.Features.Partners;

public sealed record GetPartnerAccountContextQuery
    : IRequest<CommandResult<PartnerAccountContextView>>, IAuthorizedRequest;
