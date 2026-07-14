// ABOUTME: Persists one immutable tenant-in-existing onboarding preview and its Event-owned evidence.
// ABOUTME: Stores only bounded canonical intent/evidence plus identity and hash bindings needed for execution.

using Event.ControlPlane.Domain.Common;
using Event.ControlPlane.Domain.Deployments;

namespace Event.ControlPlane.Domain.Onboarding;

public sealed class ClientOnboardingTenantPreview
{
    public const int MaximumTenantIntentLength = 32 * 1024;
    public const int MaximumPreflightEvidenceLength = 64 * 1024;

    private ClientOnboardingTenantPreview()
    {
        ProfileHash = null!;
        RequestHash = null!;
        TenantIntentJson = null!;
        EventNormalizedRequestHash = null!;
        PreflightEvidenceJson = null!;
        PreflightHash = null!;
        PolicyEvidenceHash = null!;
        PreviewHash = null!;
        EventVersion = null!;
        ManagementApiVersion = null!;
        RegistrationState = null!;
        EventCorrelationId = null!;
    }

    private ClientOnboardingTenantPreview(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid profileRevisionId,
        string profileHash,
        Guid targetManagedInstanceId,
        Guid eventInstanceId,
        string requestHash,
        string tenantIntentJson,
        string eventNormalizedRequestHash,
        string preflightEvidenceJson,
        string preflightHash,
        string policyEvidenceHash,
        string previewHash,
        string eventVersion,
        string managementApiVersion,
        string registrationState,
        string eventCorrelationId,
        DateTimeOffset assessedAt,
        DateTimeOffset expiresAt,
        DateTimeOffset createdAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        PartnerAccountId = DomainIdentity.RequireVersion7(partnerAccountId, nameof(partnerAccountId));
        CustomerAccountId = DomainIdentity.RequireVersion7(customerAccountId, nameof(customerAccountId));
        ProfileRevisionId = DomainIdentity.RequireVersion7(profileRevisionId, nameof(profileRevisionId));
        ProfileHash = DomainGuard.Sha256(profileHash, nameof(profileHash));
        TargetManagedInstanceId = DomainIdentity.RequireVersion7(
            targetManagedInstanceId,
            nameof(targetManagedInstanceId));
        EventInstanceId = DomainIdentity.RequireVersion7(eventInstanceId, nameof(eventInstanceId));
        RequestHash = DomainGuard.Sha256(requestHash, nameof(requestHash));
        TenantIntentJson = RequiredBounded(
            tenantIntentJson,
            MaximumTenantIntentLength,
            nameof(tenantIntentJson));
        EventNormalizedRequestHash = DomainGuard.Sha256(
            eventNormalizedRequestHash,
            nameof(eventNormalizedRequestHash));
        PreflightEvidenceJson = RequiredBounded(
            preflightEvidenceJson,
            MaximumPreflightEvidenceLength,
            nameof(preflightEvidenceJson));
        PreflightHash = DomainGuard.Sha256(preflightHash, nameof(preflightHash));
        PolicyEvidenceHash = DomainGuard.Sha256(policyEvidenceHash, nameof(policyEvidenceHash));
        PreviewHash = DomainGuard.Sha256(previewHash, nameof(previewHash));
        EventVersion = DomainGuard.Required(eventVersion, 100, nameof(eventVersion));
        ManagementApiVersion = DomainGuard.Required(
            managementApiVersion,
            50,
            nameof(managementApiVersion));
        RegistrationState = DomainGuard.Required(registrationState, 40, nameof(registrationState));
        EventCorrelationId = DomainGuard.Required(eventCorrelationId, 100, nameof(eventCorrelationId));
        AssessedAt = UtcTime.Require(assessedAt, nameof(assessedAt));
        UtcTime.RequireNotBefore(expiresAt, AssessedAt, nameof(expiresAt));
        ExpiresAt = expiresAt;
        CreatedAt = UtcTime.Require(createdAt, nameof(createdAt));
        if (CreatedAt < AssessedAt)
        {
            throw new ArgumentOutOfRangeException(nameof(createdAt));
        }

        DeploymentMode = EventDeploymentMode.MultiTenant;
        Ready = true;
        RequiresSchedulingRevalidation = true;
    }

    public Guid Id { get; }
    public Guid PartnerAccountId { get; }
    public Guid CustomerAccountId { get; }
    public Guid ProfileRevisionId { get; }
    public string ProfileHash { get; }
    public Guid TargetManagedInstanceId { get; }
    public Guid EventInstanceId { get; }
    public EventDeploymentMode DeploymentMode { get; }
    public string RequestHash { get; }
    public string TenantIntentJson { get; }
    public string EventNormalizedRequestHash { get; }
    public string PreflightEvidenceJson { get; }
    public string PreflightHash { get; }
    public string PolicyEvidenceHash { get; }
    public string PreviewHash { get; }
    public string EventVersion { get; }
    public string ManagementApiVersion { get; }
    public string RegistrationState { get; }
    public string EventCorrelationId { get; }
    public bool Ready { get; }
    public bool RequiresSchedulingRevalidation { get; }
    public DateTimeOffset AssessedAt { get; }
    public DateTimeOffset ExpiresAt { get; }
    public DateTimeOffset CreatedAt { get; }

    public static ClientOnboardingTenantPreview Create(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid profileRevisionId,
        string profileHash,
        Guid targetManagedInstanceId,
        Guid eventInstanceId,
        string requestHash,
        string tenantIntentJson,
        string eventNormalizedRequestHash,
        string preflightEvidenceJson,
        string preflightHash,
        string policyEvidenceHash,
        string previewHash,
        string eventVersion,
        string managementApiVersion,
        string registrationState,
        string eventCorrelationId,
        DateTimeOffset assessedAt,
        DateTimeOffset expiresAt,
        DateTimeOffset createdAt) =>
        new(
            id,
            partnerAccountId,
            customerAccountId,
            profileRevisionId,
            profileHash,
            targetManagedInstanceId,
            eventInstanceId,
            requestHash,
            tenantIntentJson,
            eventNormalizedRequestHash,
            preflightEvidenceJson,
            preflightHash,
            policyEvidenceHash,
            previewHash,
            eventVersion,
            managementApiVersion,
            registrationState,
            eventCorrelationId,
            assessedAt,
            expiresAt,
            createdAt);

    public bool IsUsableAt(DateTimeOffset at)
    {
        UtcTime.RequireNotBefore(at, CreatedAt, nameof(at));
        return at <= ExpiresAt;
    }

    private static string RequiredBounded(string value, int maximumLength, string parameterName)
    {
        var normalized = DomainGuard.Required(value, maximumLength, parameterName);
        return normalized.Length <= maximumLength
            ? normalized
            : throw new ArgumentException($"{parameterName} is too large.", parameterName);
    }
}

public sealed record ClientOnboardingExecutionBinding(
    Guid PreviewId,
    string ProfileHash,
    string PreflightHash,
    string PreviewHash,
    Guid? DedicatedDeploymentId = null,
    Guid? DedicatedDeploymentRevisionId = null,
    long? DedicatedDeploymentRevision = null,
    string? DeploymentSpecificationHash = null,
    string? DeploymentPreviewHash = null);
