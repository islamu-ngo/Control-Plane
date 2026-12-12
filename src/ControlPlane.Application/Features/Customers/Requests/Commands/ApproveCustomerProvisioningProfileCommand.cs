// ABOUTME: Defines the authorized request for hash-approving a customer profile revision.
// ABOUTME: Preserves customer, revision, and expected hash concurrency inputs.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using MediatR;

namespace ControlPlane.Application.Features.Customers;

public sealed record ApproveCustomerProvisioningProfileCommand(
    Guid CustomerAccountId,
    long Revision,
    string ExpectedProfileHash)
    : IRequest<CommandResult<CustomerProvisioningProfileRevisionView>>, IAuthorizedRequest;
