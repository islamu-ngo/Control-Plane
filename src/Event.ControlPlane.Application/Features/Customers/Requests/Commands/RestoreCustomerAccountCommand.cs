// ABOUTME: Defines the authorized request for restoring a customer account.
// ABOUTME: Preserves revision and idempotency concurrency inputs.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using MediatR;

namespace Event.ControlPlane.Application.Features.Customers;

public sealed record RestoreCustomerAccountCommand(
    Guid CustomerAccountId,
    long ExpectedRevision,
    string IdempotencyKey)
    : IRequest<CommandResult<CustomerAccountView>>, IAuthorizedRequest;
