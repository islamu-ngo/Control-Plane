// ABOUTME: Defines the authorized request for creating a customer account.
// ABOUTME: Keeps caller-supplied account metadata and idempotency input unchanged.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using MediatR;

namespace ControlPlane.Application.Features.Customers;

public sealed record CreateCustomerAccountCommand(
    string DisplayName,
    string? ExternalReference,
    string? CommercialAttributionReference,
    string IdempotencyKey)
    : IRequest<CommandResult<CustomerAccountView>>, IAuthorizedRequest;
