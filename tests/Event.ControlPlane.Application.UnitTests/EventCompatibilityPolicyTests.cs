// ABOUTME: Verifies compatibility blockers participate in the persisted approval invariant independently of plan actions.
// ABOUTME: Keeps warning-only and ordinary blocked-step behavior explicit without inventing a supported Event release.

using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Domain.Deployments;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class EventCompatibilityPolicyTests
{
    [Test]
    [Arguments(DeploymentCompatibilityState.Blocked, DeploymentPreviewAction.NoOp, true)]
    [Arguments(DeploymentCompatibilityState.Warning, DeploymentPreviewAction.Blocked, true)]
    [Arguments(DeploymentCompatibilityState.Warning, DeploymentPreviewAction.NoOp, false)]
    [Category("EventCompatibilityRefusal")]
    public async Task ApprovalInvariant_IncludesCompatibilityAndPlanBlockers(
        DeploymentCompatibilityState compatibility, DeploymentPreviewAction action, bool blocked)
    {
        var preview = new DeploymentPreviewDocument(new string('a', 64), EventDeploymentMode.SingleTenant,
            InfrastructurePlacement.ExistingManagedResources, DeploymentPreviewRisk.Low,
            new(EventResourceProfile.Standard, 1, 1, 1, 1, 1, 1, 1, 1, 7),
            [new("event-release", compatibility, "test-evidence")], [],
            [new("service", "retained", action, DeploymentPreviewRisk.Low, "observed", null, [], "retain")], []);

        await Assert.That(preview.HasBlockedSteps).IsEqualTo(blocked);
    }
}
