// ABOUTME: Defines the authorized request for one customer account projection.
// ABOUTME: Keeps the existing customer identifier and MediatR response contract.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using MediatR;

namespace Event.ControlPlane.Application.Features.Customers;

public sealed record GetCustomerAccountQuery(Guid CustomerAccountId)
    : IRequest<CommandResult<CustomerAccountView>>, IAuthorizedRequest;
