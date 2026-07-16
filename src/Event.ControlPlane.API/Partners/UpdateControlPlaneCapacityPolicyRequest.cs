// ABOUTME: Defines the optimistic-concurrency request for finite partner capacity ceilings.
// ABOUTME: Preserves the existing field names, numeric types, and generated-client contract.

namespace Event.ControlPlane.API.Partners;

public sealed record UpdateControlPlaneCapacityPolicyRequest(
    long ExpectedRevision,
    int MaximumActiveCustomers,
    int MaximumManagedInstancesPerCustomer,
    int MaximumActiveOperations,
    int MaximumActiveOnboardingPerCustomer,
    int MaximumProviderProfilesPerCustomer,
    int MaximumActiveOperationsPerDeployment);
