// ABOUTME: Defines the authorized request for all profile revisions of one customer.
// ABOUTME: Preserves the read-only revision-list response contract.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using MediatR;

namespace Event.ControlPlane.Application.Features.Customers;

public sealed record ListCustomerProvisioningProfilesQuery(Guid CustomerAccountId)
    : IRequest<CommandResult<IReadOnlyList<CustomerProvisioningProfileRevisionView>>>, IAuthorizedRequest;
