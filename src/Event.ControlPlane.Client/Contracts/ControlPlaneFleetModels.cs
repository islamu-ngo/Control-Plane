// ABOUTME: Defines transport-neutral partner and customer models for the managed Event fleet UI.
// ABOUTME: Carries server-supplied HAL links so client affordances never infer operator authority.

namespace Event.ControlPlane.Client.Contracts;

public enum ControlPlaneAccountStatus
{
    Active,
    Inactive
}

public sealed record ControlPlanePartner(
    Guid Id,
    string DisplayName,
    ControlPlaneAccountStatus Status,
    long Revision,
    ControlPlaneCapacityPolicy CapacityPolicy,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record ControlPlaneCapacityPolicy(
    int MaximumActiveCustomers,
    int MaximumManagedInstancesPerCustomer,
    int MaximumActiveOperations,
    int MaximumActiveOnboardingPerCustomer,
    int MaximumProviderProfilesPerCustomer,
    int MaximumActiveOperationsPerDeployment);

public sealed record ControlPlaneCapacityPolicyUpdateRequest(
    long ExpectedRevision,
    ControlPlaneCapacityPolicy Policy);

public sealed record ControlPlanePartnerContext(
    ControlPlanePartner? Partner,
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links) : IControlPlaneHalResource;

public sealed record ControlPlanePartnerBootstrapRequest(string DisplayName);

public sealed record ControlPlaneCustomer(
    Guid Id,
    Guid PartnerAccountId,
    string DisplayName,
    string? ExternalReference,
    string? CommercialAttributionReference,
    ControlPlaneAccountStatus Status,
    long Revision,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links) : IControlPlaneHalResource;

public sealed record ControlPlaneCustomerCreateRequest(
    string DisplayName,
    string? ExternalReference,
    string? CommercialAttributionReference);

public sealed record ControlPlaneCustomerUpdateRequest(
    long ExpectedRevision,
    string DisplayName,
    string? ExternalReference,
    string? CommercialAttributionReference);

public sealed record ControlPlaneCustomerOperationsSummary(
    ControlPlaneCustomer Customer,
    long DeploymentCount,
    long ManagedInstanceCount,
    long OperationCount,
    long IncidentCount,
    long SupportGrantCount,
    IReadOnlyList<ControlPlaneCustomerDeployment> Deployments,
    IReadOnlyList<ControlPlaneCustomerManagedInstance> ManagedInstances,
    IReadOnlyList<ControlPlaneCustomerOperation> Operations,
    IReadOnlyList<ControlPlaneCustomerIncident> Incidents,
    IReadOnlyList<ControlPlaneCustomerSupportGrant> SupportGrants,
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links) : IControlPlaneHalResource;

public sealed record ControlPlaneCustomerDeployment(
    Guid Id,
    string DisplayName,
    string Status,
    ControlPlaneEventDeploymentMode EventDeploymentMode,
    DateTimeOffset UpdatedAt);

public sealed record ControlPlaneCustomerManagedInstance(
    Guid Id,
    Guid? DeploymentId,
    string DisplayName,
    ControlPlaneEventDeploymentMode EventDeploymentMode,
    ControlPlaneInstanceRegistrationState RegistrationState,
    ControlPlaneInstanceTrustState TrustState,
    ControlPlaneInstanceCompatibilityState CompatibilityState,
    ControlPlaneInstanceHealthState HealthState,
    string ProviderState,
    DateTimeOffset? ObservedAt,
    bool IsFresh,
    DateTimeOffset UpdatedAt);

public sealed record ControlPlaneCustomerOperation(
    Guid Id,
    string Kind,
    string Status,
    Guid? DeploymentId,
    Guid? ManagedEventInstanceId,
    Guid? ClientOnboardingOrderId,
    string CurrentStep,
    string? TerminalErrorCode,
    DateTimeOffset UpdatedAt);

public sealed record ControlPlaneCustomerIncident(
    Guid Id,
    Guid ManagedEventInstanceId,
    Guid? DeploymentId,
    string Code,
    string Severity,
    string Status,
    DateTimeOffset UpdatedAt);

public sealed record ControlPlaneCustomerSupportGrant(
    Guid Id,
    Guid ManagedEventInstanceId,
    string AccessMode,
    string Status,
    DateTimeOffset ExpiresAt);

public enum ControlPlaneFleetProviderState
{
    Unknown,
    Matched,
    Drifted,
    Indeterminate
}

public enum ControlPlaneFleetFreshnessState
{
    Unknown,
    Fresh,
    Stale
}

public enum ControlPlaneFleetSort
{
    UpdatedDescending,
    NameAscending,
    HealthAscending
}

public sealed record ControlPlaneFleetFilter(
    Guid? CustomerAccountId = null,
    ControlPlaneInstanceRegistrationState? RegistrationState = null,
    ControlPlaneEventDeploymentMode? EventDeploymentMode = null,
    ControlPlaneInstanceHealthState? HealthState = null,
    ControlPlaneFleetProviderState? ProviderState = null,
    bool? HasOpenIncident = null,
    ControlPlaneFleetFreshnessState? FreshnessState = null,
    ControlPlaneFleetSort Sort = ControlPlaneFleetSort.UpdatedDescending,
    int PageNumber = 1,
    int PageSize = 50);

public sealed record ControlPlaneFleetInstance(
    Guid Id,
    Guid CustomerAccountId,
    string CustomerDisplayName,
    ControlPlaneAccountStatus CustomerStatus,
    Guid? DeploymentId,
    string DisplayName,
    ControlPlaneEventDeploymentMode EventDeploymentMode,
    ControlPlaneManagedEventEnvironment Environment,
    ControlPlaneInstanceRegistrationState RegistrationState,
    ControlPlaneInstanceTrustState TrustState,
    ControlPlaneInstanceCompatibilityState CompatibilityState,
    ControlPlaneInstanceHealthState HealthState,
    ControlPlaneFleetProviderState ProviderState,
    ControlPlaneFleetFreshnessState FreshnessState,
    int OpenIncidentCount,
    DateTimeOffset? ObservedAt,
    DateTimeOffset UpdatedAt);

public sealed record ControlPlaneFleetSummary(
    int Total,
    int Healthy,
    int Degraded,
    int Unavailable,
    int UnknownHealth,
    int ProviderDrifted,
    int ProviderIndeterminate,
    int Stale,
    int WithOpenIncidents);

public sealed record ControlPlaneFleetOperations(
    IReadOnlyList<ControlPlaneFleetInstance> Items,
    ControlPlaneFleetSummary Summary,
    int PageNumber,
    int PageSize,
    long TotalCount,
    long TotalPages,
    bool IsTruncated,
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links) : IControlPlaneHalResource;

public sealed record ControlPlanePage<T>(
    IReadOnlyList<T> Items,
    int PageNumber,
    int PageSize,
    long TotalCount,
    long TotalPages,
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links) : IControlPlaneHalResource;
