// ABOUTME: Defines the authorized request for cloning a customer provisioning profile revision.
// ABOUTME: Preserves source revision, expected hash, and optional replacement profile inputs.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using MediatR;

namespace ControlPlane.Application.Features.Customers;

public sealed record CloneCustomerProvisioningProfileCommand(
    Guid CustomerAccountId,
    long SourceRevision,
    string ExpectedSourceProfileHash,
    CustomerProvisioningProfileInput? ReplacementProfile)
    : IRequest<CommandResult<CustomerProvisioningProfileRevisionView>>, IAuthorizedRequest;
