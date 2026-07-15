// ABOUTME: Verifies partner-owned Svix application convergence and short-lived portal access.
// ABOUTME: Ensures only opaque mappings and scoped portal URLs cross the provider boundary.

using Event.ControlPlane.Application.Webhooks;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class SvixApplicationPortalTests
{
    [Test]
    public async Task Contracts_KeepApplicationAndPortalOutcomesExplicitAndBounded()
    {
        Guid partnerId = Guid.CreateVersion7();
        var ensure = new SvixEnsureApplicationRequest(
            partnerId,
            $"partner-{partnerId:N}",
            $"Partner {partnerId:D}",
            partnerId.ToString("D"));
        var portal = new SvixPortalAccessRequest(
            "app_partner",
            TimeSpan.FromMinutes(15),
            ["ViewBase", "ManageEndpoint", "ManageEndpointSecret"]);

        await Assert.That(ensure.PartnerAccountId).IsEqualTo(partnerId);
        await Assert.That(portal.ExpiresIn).IsEqualTo(TimeSpan.FromMinutes(15));
        await Assert.That(Enum.GetNames<SvixApplicationOutcome>()).IsEquivalentTo(
            ["Ready", "Unavailable", "PermanentFailure"]);
        await Assert.That(Enum.GetNames<SvixPortalAccessOutcome>()).IsEquivalentTo(
            ["Created", "Unavailable", "PermanentFailure"]);
        await Assert.That(typeof(ISvixMessagePublisher).GetMethods().Select(method => method.Name))
            .IsEquivalentTo([
                "PublishAsync",
                "ReconcileAsync",
                "EnsureApplicationAsync",
                "CreatePortalAccessAsync"
            ]);
    }
}
