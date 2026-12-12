// ABOUTME: Defines the authorized request for one customer profile revision.
// ABOUTME: Preserves customer and revision lookup inputs.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using MediatR;

namespace ControlPlane.Application.Features.Customers;

public sealed record GetCustomerProvisioningProfileQuery(
    Guid CustomerAccountId,
    long Revision)
    : IRequest<CommandResult<CustomerProvisioningProfileRevisionView>>, IAuthorizedRequest;
