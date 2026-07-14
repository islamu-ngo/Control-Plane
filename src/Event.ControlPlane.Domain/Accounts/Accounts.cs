// ABOUTME: Models the local partner boundary and its customer accounts with minimal attribution metadata.
// ABOUTME: Keeps customer ownership explicit and excludes Event users, billing, pricing, and payment concepts.

using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Accounts;

public enum AccountStatus
{
    Active,
    Inactive
}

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

public sealed class PartnerAccount
{
    private PartnerAccount(Guid id, string displayName, DateTimeOffset createdAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        DisplayName = DomainGuard.Required(displayName, 200, nameof(displayName));
        CreatedAt = UtcTime.Require(createdAt, nameof(createdAt));
        UpdatedAt = CreatedAt;
        Status = AccountStatus.Active;
        CapacityPolicy = ControlPlaneCapacityPolicy.Default();
        Revision = 1;
    }

    public Guid Id { get; }
    public string DisplayName { get; private set; }
    public AccountStatus Status { get; private set; }
    public ControlPlaneCapacityPolicy CapacityPolicy { get; private set; }
    public long Revision { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static PartnerAccount Create(Guid id, string displayName, DateTimeOffset createdAt) =>
        new(id, displayName, createdAt);

    public void Rename(string displayName, DateTimeOffset changedAt)
    {
        EnsureChangedAt(changedAt);
        DisplayName = DomainGuard.Required(displayName, 200, nameof(displayName));
        Revision = checked(Revision + 1);
        UpdatedAt = changedAt;
    }

    public void SetStatus(AccountStatus status, DateTimeOffset changedAt)
    {
        EnsureChangedAt(changedAt);
        Status = status;
        Revision = checked(Revision + 1);
        UpdatedAt = changedAt;
    }

    public void UpdateCapacityPolicy(ControlPlaneCapacityPolicy policy, DateTimeOffset changedAt)
    {
        ArgumentNullException.ThrowIfNull(policy);
        EnsureChangedAt(changedAt);
        if (Status != AccountStatus.Active)
        {
            throw new InvalidOperationException("Only an active partner can change capacity policy.");
        }

        CapacityPolicy = policy;
        Revision = checked(Revision + 1);
        UpdatedAt = changedAt;
    }

    private void EnsureChangedAt(DateTimeOffset changedAt) =>
        UtcTime.RequireNotBefore(changedAt, UpdatedAt, nameof(changedAt));
}

public sealed class CustomerAccount
{
    private CustomerAccount(
        Guid id,
        Guid partnerAccountId,
        string displayName,
        string? externalReference,
        string? commercialAttributionReference,
        DateTimeOffset createdAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        PartnerAccountId = DomainIdentity.RequireVersion7(partnerAccountId, nameof(partnerAccountId));
        DisplayName = DomainGuard.Required(displayName, 200, nameof(displayName));
        ExternalReference = DomainGuard.Optional(externalReference, 100, nameof(externalReference));
        CommercialAttributionReference = DomainGuard.Optional(
            commercialAttributionReference,
            100,
            nameof(commercialAttributionReference));
        CreatedAt = UtcTime.Require(createdAt, nameof(createdAt));
        UpdatedAt = CreatedAt;
        Status = AccountStatus.Active;
        Revision = 1;
    }

    public Guid Id { get; }
    public Guid PartnerAccountId { get; }
    public string DisplayName { get; private set; }
    public string? ExternalReference { get; private set; }
    public string? CommercialAttributionReference { get; private set; }
    public AccountStatus Status { get; private set; }
    public long Revision { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static CustomerAccount Create(
        Guid id,
        Guid partnerAccountId,
        string displayName,
        string? externalReference,
        string? commercialAttributionReference,
        DateTimeOffset createdAt) =>
        new(
            id,
            partnerAccountId,
            displayName,
            externalReference,
            commercialAttributionReference,
            createdAt);

    public void Update(
        string displayName,
        string? externalReference,
        string? commercialAttributionReference,
        DateTimeOffset changedAt)
    {
        UtcTime.RequireNotBefore(changedAt, UpdatedAt, nameof(changedAt));
        DisplayName = DomainGuard.Required(displayName, 200, nameof(displayName));
        ExternalReference = DomainGuard.Optional(externalReference, 100, nameof(externalReference));
        CommercialAttributionReference = DomainGuard.Optional(
            commercialAttributionReference,
            100,
            nameof(commercialAttributionReference));
        Revision = checked(Revision + 1);
        UpdatedAt = changedAt;
    }

    public void SetStatus(AccountStatus status, DateTimeOffset changedAt)
    {
        UtcTime.RequireNotBefore(changedAt, UpdatedAt, nameof(changedAt));
        Status = status;
        Revision = checked(Revision + 1);
        UpdatedAt = changedAt;
    }
}
