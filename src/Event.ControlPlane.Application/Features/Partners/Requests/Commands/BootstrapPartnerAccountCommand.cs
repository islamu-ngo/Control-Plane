// ABOUTME: Defines the authorized request that bootstraps the installation partner account.
// ABOUTME: Keeps partner ownership server-generated and accepts only its display name.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using MediatR;

namespace Event.ControlPlane.Application.Features.Partners;

public sealed record BootstrapPartnerAccountCommand(string DisplayName)
    : IRequest<CommandResult<PartnerAccountView>>, IAuthorizedRequest;
