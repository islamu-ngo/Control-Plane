// ABOUTME: Persists an immutable deployment specification and preview pair as a numbered revision.
// ABOUTME: Binds approval to exact hashes and refuses approval while deterministic preview blockers remain.

using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Deployments;

public enum EventDeploymentRevisionStatus
{
    Draft,
    Approved
}

public sealed class EventDeploymentRevision
{
    private EventDeploymentRevision()
    {
        SpecificationJson = null!;
        SpecificationHash = null!;
        PreviewJson = null!;
        PreviewHash = null!;
    }

    private EventDeploymentRevision(
        Guid id,
        Guid deploymentId,
        long revision,
        string specificationJson,
        string specificationHash,
        string previewJson,
        string previewHash,
        bool hasBlockedSteps,
        DateTimeOffset createdAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        DeploymentId = DomainIdentity.RequireVersion7(deploymentId, nameof(deploymentId));
        if (revision <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(revision));
        }

        Revision = revision;
        SpecificationJson = DomainGuard.Required(specificationJson, 131_072, nameof(specificationJson));
        SpecificationHash = DomainGuard.Sha256(specificationHash, nameof(specificationHash));
        PreviewJson = DomainGuard.Required(previewJson, 262_144, nameof(previewJson));
        PreviewHash = DomainGuard.Sha256(previewHash, nameof(previewHash));
        HasBlockedSteps = hasBlockedSteps;
        Status = EventDeploymentRevisionStatus.Draft;
        CreatedAt = UtcTime.Require(createdAt, nameof(createdAt));
    }

    public Guid Id { get; }
    public Guid DeploymentId { get; }
    public long Revision { get; }
    public string SpecificationJson { get; }
    public string SpecificationHash { get; }
    public string PreviewJson { get; }
    public string PreviewHash { get; }
    public bool HasBlockedSteps { get; }
    public EventDeploymentRevisionStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset? ApprovedAt { get; private set; }

    public static EventDeploymentRevision CreateDraft(
        Guid id,
        Guid deploymentId,
        long revision,
        string specificationJson,
        string specificationHash,
        string previewJson,
        string previewHash,
        bool hasBlockedSteps,
        DateTimeOffset createdAt) =>
        new(
            id,
            deploymentId,
            revision,
            specificationJson,
            specificationHash,
            previewJson,
            previewHash,
            hasBlockedSteps,
            createdAt);

    public void Approve(
        string expectedSpecificationHash,
        string expectedPreviewHash,
        DateTimeOffset approvedAt)
    {
        if (!string.Equals(SpecificationHash, expectedSpecificationHash, StringComparison.Ordinal)
            || !string.Equals(PreviewHash, expectedPreviewHash, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The approval hashes do not match this revision.");
        }

        if (HasBlockedSteps)
        {
            throw new InvalidOperationException("A preview with blocked steps cannot be approved.");
        }

        UtcTime.RequireNotBefore(approvedAt, CreatedAt, nameof(approvedAt));
        if (Status == EventDeploymentRevisionStatus.Approved)
        {
            return;
        }

        Status = EventDeploymentRevisionStatus.Approved;
        ApprovedAt = approvedAt;
    }

}
