// ABOUTME: Defines the authorized request for the installation's active partner account.
// ABOUTME: Preserves its existing MediatR response contract.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using MediatR;

namespace Event.ControlPlane.Application.Features.Partners;

public sealed record GetCurrentPartnerAccountQuery
    : IRequest<CommandResult<PartnerAccountView>>, IAuthorizedRequest;
