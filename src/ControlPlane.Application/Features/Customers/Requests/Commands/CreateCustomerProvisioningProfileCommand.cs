// ABOUTME: Defines the authorized request for a customer's first provisioning profile revision.
// ABOUTME: Preserves the customer identifier and nullable profile input contract.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using MediatR;

namespace ControlPlane.Application.Features.Customers;

public sealed record CreateCustomerProvisioningProfileCommand(
    Guid CustomerAccountId,
    CustomerProvisioningProfileInput? Profile)
    : IRequest<CommandResult<CustomerProvisioningProfileRevisionView>>, IAuthorizedRequest;
