// ABOUTME: Maps persisted Event deployment revisions to their existing Application view contract.
// ABOUTME: Keeps revision projection logic separate from command and query dispatch.

using ControlPlane.Domain.Deployments;

namespace ControlPlane.Application.Features.Deployments;

internal static class DeploymentRevisionView
{
    public static EventDeploymentRevisionView From(
        EventDeploymentRevision revision,
        DeploymentPreviewDocument preview,
        bool canProvision = false) =>
        new(
            revision.Id,
            revision.DeploymentId,
            revision.Revision,
            revision.Status,
            revision.SpecificationHash,
            revision.PreviewHash,
            revision.HasBlockedSteps,
            canProvision,
            preview,
            revision.CreatedAt,
            revision.ApprovedAt);
}
