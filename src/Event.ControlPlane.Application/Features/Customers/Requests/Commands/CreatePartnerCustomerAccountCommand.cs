// ABOUTME: Defines the partner-machine authorized request for customer account creation.
// ABOUTME: Preserves machine permission, metadata, and idempotency inputs unchanged.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using MediatR;

namespace Event.ControlPlane.Application.Features.Customers;

public sealed record CreatePartnerCustomerAccountCommand(
    string DisplayName,
    string? ExternalReference,
    string? CommercialAttributionReference,
    string IdempotencyKey)
    : IRequest<CommandResult<CustomerAccountView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.CustomersCreate;
}
