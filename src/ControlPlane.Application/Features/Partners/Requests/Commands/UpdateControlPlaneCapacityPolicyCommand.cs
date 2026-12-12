// ABOUTME: Defines the authorized request that updates the partner capacity policy.
// ABOUTME: Preserves all policy ceilings and the optimistic revision contract.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using MediatR;

namespace ControlPlane.Application.Features.Partners;

public sealed record UpdateControlPlaneCapacityPolicyCommand(
    long ExpectedRevision,
    int MaximumActiveCustomers,
    int MaximumManagedInstancesPerCustomer,
    int MaximumActiveOperations,
    int MaximumActiveOnboardingPerCustomer,
    int MaximumProviderProfilesPerCustomer,
    int MaximumActiveOperationsPerDeployment)
    : IRequest<CommandResult<PartnerAccountView>>, IAuthorizedRequest;
