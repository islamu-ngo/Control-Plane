// ABOUTME: Defines bounded Control Plane capacity limits for active partner accounts.
// ABOUTME: Keeps default limits and validation independent from account persistence concerns.

namespace Event.ControlPlane.Domain.Accounts;

public sealed class ControlPlaneCapacityPolicy
{
    public const int DefaultMaximumActiveCustomers = 100;
    public const int DefaultMaximumManagedInstancesPerCustomer = 20;
    public const int DefaultMaximumActiveOperations = 50;
    public const int DefaultMaximumActiveOnboardingPerCustomer = 20;
    public const int DefaultMaximumProviderProfilesPerCustomer = 20;
    public const int DefaultMaximumActiveOperationsPerDeployment = 1;

    private ControlPlaneCapacityPolicy()
    {
    }

    private ControlPlaneCapacityPolicy(
        int maximumActiveCustomers,
        int maximumManagedInstancesPerCustomer,
        int maximumActiveOperations,
        int maximumActiveOnboardingPerCustomer,
        int maximumProviderProfilesPerCustomer,
        int maximumActiveOperationsPerDeployment)
    {
        MaximumActiveCustomers = Require(maximumActiveCustomers, 10_000, nameof(maximumActiveCustomers));
        MaximumManagedInstancesPerCustomer = Require(
            maximumManagedInstancesPerCustomer,
            1_000,
            nameof(maximumManagedInstancesPerCustomer));
        MaximumActiveOperations = Require(maximumActiveOperations, 1_000, nameof(maximumActiveOperations));
        MaximumActiveOnboardingPerCustomer = Require(
            maximumActiveOnboardingPerCustomer,
            1_000,
            nameof(maximumActiveOnboardingPerCustomer));
        MaximumProviderProfilesPerCustomer = Require(
            maximumProviderProfilesPerCustomer,
            1_000,
            nameof(maximumProviderProfilesPerCustomer));
        MaximumActiveOperationsPerDeployment = Require(
            maximumActiveOperationsPerDeployment,
            20,
            nameof(maximumActiveOperationsPerDeployment));
    }

    public int MaximumActiveCustomers { get; }
    public int MaximumManagedInstancesPerCustomer { get; }
    public int MaximumActiveOperations { get; }
    public int MaximumActiveOnboardingPerCustomer { get; }
    public int MaximumProviderProfilesPerCustomer { get; }
    public int MaximumActiveOperationsPerDeployment { get; }

    public static ControlPlaneCapacityPolicy Default() =>
        Create(
            DefaultMaximumActiveCustomers,
            DefaultMaximumManagedInstancesPerCustomer,
            DefaultMaximumActiveOperations,
            DefaultMaximumActiveOnboardingPerCustomer,
            DefaultMaximumProviderProfilesPerCustomer,
            DefaultMaximumActiveOperationsPerDeployment);

    public static ControlPlaneCapacityPolicy Create(
        int maximumActiveCustomers,
        int maximumManagedInstancesPerCustomer,
        int maximumActiveOperations,
        int maximumActiveOnboardingPerCustomer,
        int maximumProviderProfilesPerCustomer,
        int maximumActiveOperationsPerDeployment) =>
        new(
            maximumActiveCustomers,
            maximumManagedInstancesPerCustomer,
            maximumActiveOperations,
            maximumActiveOnboardingPerCustomer,
            maximumProviderProfilesPerCustomer,
            maximumActiveOperationsPerDeployment);

    private static int Require(int value, int maximum, string parameterName) =>
        value is >= 1 && value <= maximum
            ? value
            : throw new ArgumentOutOfRangeException(parameterName);
}
