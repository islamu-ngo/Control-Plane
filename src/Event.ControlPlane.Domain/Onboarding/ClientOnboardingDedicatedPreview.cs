// ABOUTME: Persists a deterministic dedicated-onboarding receipt over an approved deployment revision.
// ABOUTME: Binds public capability and target evidence without storing provider or registration credentials.

using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Onboarding;

public sealed class ClientOnboardingDedicatedPreview
{
    public static readonly TimeSpan MaximumLifetime = TimeSpan.FromMinutes(15);

    private ClientOnboardingDedicatedPreview()
    {
        ProfileHash = null!;
        RequestHash = null!;
        SpecificationHash = null!;
        DeploymentPreviewHash = null!;
        CapabilityEvidenceHash = null!;
        TargetServerUuid = null!;
        PreviewHash = null!;
    }

    private ClientOnboardingDedicatedPreview(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid profileRevisionId,
        string profileHash,
        Guid deploymentId,
        Guid deploymentRevisionId,
        long deploymentRevision,
        string requestHash,
        string specificationHash,
        string deploymentPreviewHash,
        Guid infrastructureConnectionId,
        string capabilityEvidenceHash,
        string targetServerUuid,
        string previewHash,
        DateTimeOffset assessedAt,
        DateTimeOffset expiresAt,
        DateTimeOffset createdAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        PartnerAccountId = DomainIdentity.RequireVersion7(partnerAccountId, nameof(partnerAccountId));
        CustomerAccountId = DomainIdentity.RequireVersion7(customerAccountId, nameof(customerAccountId));
        ProfileRevisionId = DomainIdentity.RequireVersion7(profileRevisionId, nameof(profileRevisionId));
        ProfileHash = DomainGuard.Sha256(profileHash, nameof(profileHash));
        DeploymentId = DomainIdentity.RequireVersion7(deploymentId, nameof(deploymentId));
        DeploymentRevisionId = DomainIdentity.RequireVersion7(
            deploymentRevisionId,
            nameof(deploymentRevisionId));
        if (deploymentRevision <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(deploymentRevision));
        }

        DeploymentRevision = deploymentRevision;
        RequestHash = DomainGuard.Sha256(requestHash, nameof(requestHash));
        SpecificationHash = DomainGuard.Sha256(specificationHash, nameof(specificationHash));
        DeploymentPreviewHash = DomainGuard.Sha256(
            deploymentPreviewHash,
            nameof(deploymentPreviewHash));
        InfrastructureConnectionId = DomainIdentity.RequireVersion7(
            infrastructureConnectionId,
            nameof(infrastructureConnectionId));
        CapabilityEvidenceHash = DomainGuard.Sha256(
            capabilityEvidenceHash,
            nameof(capabilityEvidenceHash));
        TargetServerUuid = DomainGuard.Required(targetServerUuid, 200, nameof(targetServerUuid));
        PreviewHash = DomainGuard.Sha256(previewHash, nameof(previewHash));
        AssessedAt = UtcTime.Require(assessedAt, nameof(assessedAt));
        ExpiresAt = UtcTime.Require(expiresAt, nameof(expiresAt));
        CreatedAt = UtcTime.Require(createdAt, nameof(createdAt));
        if (ExpiresAt <= AssessedAt
            || ExpiresAt - AssessedAt > MaximumLifetime
            || CreatedAt < AssessedAt)
        {
            throw new ArgumentOutOfRangeException(nameof(expiresAt));
        }
    }

    public Guid Id { get; }
    public Guid PartnerAccountId { get; }
    public Guid CustomerAccountId { get; }
    public Guid ProfileRevisionId { get; }
    public string ProfileHash { get; }
    public Guid DeploymentId { get; }
    public Guid DeploymentRevisionId { get; }
    public long DeploymentRevision { get; }
    public string RequestHash { get; }
    public string SpecificationHash { get; }
    public string DeploymentPreviewHash { get; }
    public Guid InfrastructureConnectionId { get; }
    public string CapabilityEvidenceHash { get; }
    public string TargetServerUuid { get; }
    public string PreviewHash { get; }
    public DateTimeOffset AssessedAt { get; }
    public DateTimeOffset ExpiresAt { get; }
    public DateTimeOffset CreatedAt { get; }

    public static ClientOnboardingDedicatedPreview Create(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid profileRevisionId,
        string profileHash,
        Guid deploymentId,
        Guid deploymentRevisionId,
        long deploymentRevision,
        string requestHash,
        string specificationHash,
        string deploymentPreviewHash,
        Guid infrastructureConnectionId,
        string capabilityEvidenceHash,
        string targetServerUuid,
        string previewHash,
        DateTimeOffset assessedAt,
        DateTimeOffset expiresAt,
        DateTimeOffset createdAt) =>
        new(
            id,
            partnerAccountId,
            customerAccountId,
            profileRevisionId,
            profileHash,
            deploymentId,
            deploymentRevisionId,
            deploymentRevision,
            requestHash,
            specificationHash,
            deploymentPreviewHash,
            infrastructureConnectionId,
            capabilityEvidenceHash,
            targetServerUuid,
            previewHash,
            assessedAt,
            expiresAt,
            createdAt);

    public bool IsUsableAt(DateTimeOffset at)
    {
        UtcTime.RequireNotBefore(at, CreatedAt, nameof(at));
        return at <= ExpiresAt;
    }
}
