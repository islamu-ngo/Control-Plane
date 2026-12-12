// ABOUTME: Defines the authorized request for updating a customer account.
// ABOUTME: Preserves revision and idempotency inputs used by the mutation handler.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using MediatR;

namespace ControlPlane.Application.Features.Customers;

public sealed record UpdateCustomerAccountCommand(
    Guid CustomerAccountId,
    long ExpectedRevision,
    string DisplayName,
    string? ExternalReference,
    string? CommercialAttributionReference,
    string IdempotencyKey)
    : IRequest<CommandResult<CustomerAccountView>>, IAuthorizedRequest;
