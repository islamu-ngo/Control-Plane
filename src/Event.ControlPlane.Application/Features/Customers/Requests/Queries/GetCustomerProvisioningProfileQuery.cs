// ABOUTME: Defines the authorized request for one customer profile revision.
// ABOUTME: Preserves customer and revision lookup inputs.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using MediatR;

namespace Event.ControlPlane.Application.Features.Customers;

public sealed record GetCustomerProvisioningProfileQuery(
    Guid CustomerAccountId,
    long Revision)
    : IRequest<CommandResult<CustomerProvisioningProfileRevisionView>>, IAuthorizedRequest;
