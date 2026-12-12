// ABOUTME: Defines the authorized request for archiving a customer account.
// ABOUTME: Preserves revision and idempotency concurrency inputs.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using MediatR;

namespace ControlPlane.Application.Features.Customers;

public sealed record ArchiveCustomerAccountCommand(
    Guid CustomerAccountId,
    long ExpectedRevision,
    string IdempotencyKey)
    : IRequest<CommandResult<CustomerAccountView>>, IAuthorizedRequest;
