// ABOUTME: Verifies the provider-neutral outbound webhook publication lifecycle and immutable evidence.
// ABOUTME: Proves stable identity, lease recovery, ambiguity, terminal idempotency, and secret-free state.

using Event.ControlPlane.Domain.Webhooks;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class OutboundWebhookPublicationTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 7, 15, 18, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task Create_PreservesStableIdentityOwnerAndPayloadFingerprint()
    {
        var publication = CreatePublication();

        await Assert.That(publication.Id).IsEqualTo(Id(1));
        await Assert.That(publication.EventId).IsEqualTo(Id(1));
        await Assert.That(publication.PartnerAccountId).IsEqualTo(Id(2));
        await Assert.That(publication.CustomerAccountId).IsEqualTo(Id(3));
        await Assert.That(publication.OwnerType).IsEqualTo("client_onboarding_order");
        await Assert.That(publication.OwnerId).IsEqualTo(Id(4));
        await Assert.That(publication.IdempotencyKey).IsEqualTo("onboarding-event:019b1234");
        await Assert.That(publication.EventType).IsEqualTo("client_onboarding.accepted");
        await Assert.That(publication.SchemaVersion).IsEqualTo(1);
        await Assert.That(publication.PayloadHash).IsEqualTo(new string('a', 64));
        await Assert.That(publication.PayloadLength).IsEqualTo(512);
        await Assert.That(publication.Status).IsEqualTo(OutboundWebhookPublicationStatus.Pending);
        await Assert.That(publication.AttemptCount).IsEqualTo(0);
    }

    [Test]
    public async Task Claim_RequiresExactOwnerAndRecoversOnlyAfterLeaseExpiry()
    {
        var publication = CreatePublication();

        await Assert.That(publication.TryClaim("worker-one", Now, TimeSpan.FromMinutes(1))).IsTrue();
        await Assert.That(publication.TryClaim(
            "worker-two",
            Now.AddSeconds(59),
            TimeSpan.FromMinutes(1))).IsFalse();
        await Assert.That(publication.TryClaim(
            "worker-two",
            Now.AddMinutes(1),
            TimeSpan.FromMinutes(1))).IsTrue();
        publication.BeginAttempt("worker-two", Now.AddMinutes(1));
        await Assert.That(() => publication.BeginAttempt("worker-two", Now.AddMinutes(1)))
            .Throws<InvalidOperationException>();

        await Assert.That(() => publication.MarkRetryableFailure(
                "worker-one",
                "provider-unavailable",
                Now.AddMinutes(1),
                Now.AddMinutes(2)))
            .Throws<InvalidOperationException>();

        publication.MarkRetryableFailure(
            "worker-two",
            "provider-unavailable",
            Now.AddMinutes(1),
            Now.AddMinutes(2));
        await Assert.That(publication.Status)
            .IsEqualTo(OutboundWebhookPublicationStatus.RetryScheduled);
        await Assert.That(publication.TryClaim(
            "worker-three",
            Now.AddMinutes(1).AddSeconds(59),
            TimeSpan.FromMinutes(1))).IsFalse();
        await Assert.That(publication.TryClaim(
            "worker-three",
            Now.AddMinutes(2),
            TimeSpan.FromMinutes(1))).IsTrue();
    }

    [Test]
    public async Task PublishAcceptanceMarker_RemainsClaimedAndKeepsImmutableIdentity()
    {
        var publication = CreatePublication();
        publication.TryClaim("worker", Now, TimeSpan.FromMinutes(1));
        publication.BeginAttempt("worker", Now);
        publication.MarkPublishAcceptancePending(
            "worker",
            "app_opaque",
            Now,
            Now.AddHours(12));

        await Assert.That(publication.Status).IsEqualTo(OutboundWebhookPublicationStatus.Claimed);
        await Assert.That(publication.ProviderApplicationReference).IsEqualTo("app_opaque");
        await Assert.That(publication.AmbiguousSinceAt).IsEqualTo(Now);
        await Assert.That(publication.ReconcileUntil).IsEqualTo(Now.AddHours(12));
        await Assert.That(() => publication.MarkPublishAcceptancePending(
                "worker",
                "different_app",
                Now,
                Now.AddHours(12)))
            .Throws<InvalidOperationException>();
        await Assert.That(() => publication.MarkPublishAcceptancePending(
                "worker",
                "app_opaque",
                Now,
                Now.AddHours(13)))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task AmbiguousAcceptance_ReconcilesSameIdentityAndCompletesIdempotently()
    {
        var publication = CreatePublication();
        publication.TryClaim("worker", Now, TimeSpan.FromMinutes(1));
        publication.BeginAttempt("worker", Now);
        publication.MarkAmbiguous(
            "worker",
            "app_opaque",
            "provider-acceptance-ambiguous",
            Now.AddSeconds(1),
            Now.AddMinutes(1),
            Now.AddHours(12));

        await Assert.That(publication.Status).IsEqualTo(OutboundWebhookPublicationStatus.Ambiguous);
        await Assert.That(publication.ProviderApplicationReference).IsEqualTo("app_opaque");
        await Assert.That(publication.AmbiguousSinceAt).IsEqualTo(Now.AddSeconds(1));
        await Assert.That(publication.ReconcileUntil).IsEqualTo(Now.AddHours(12));
        await Assert.That(publication.TryClaim(
            "reconciler",
            Now.AddSeconds(59),
            TimeSpan.FromMinutes(1))).IsFalse();
        await Assert.That(publication.TryClaim(
            "reconciler",
            Now.AddMinutes(1),
            TimeSpan.FromMinutes(1))).IsTrue();
        publication.BeginAttempt("reconciler", Now.AddMinutes(1));
        publication.MarkPublished(
            "reconciler",
            "app_opaque",
            "msg_opaque",
            Now.AddMinutes(1));
        publication.MarkPublished(
            "ignored-after-terminal",
            "app_opaque",
            "msg_opaque",
            Now.AddMinutes(2));

        await Assert.That(publication.Status).IsEqualTo(OutboundWebhookPublicationStatus.Published);
        await Assert.That(publication.EventId).IsEqualTo(Id(1));
        await Assert.That(publication.ProviderMessageReference).IsEqualTo("msg_opaque");
        await Assert.That(publication.PublishedAt).IsEqualTo(Now.AddMinutes(1));
        await Assert.That(publication.TryClaim(
            "worker",
            Now.AddMinutes(3),
            TimeSpan.FromMinutes(1))).IsFalse();
        await Assert.That(() => publication.MarkPublished(
                "worker",
                "app_opaque",
                "different_message",
                Now.AddMinutes(3)))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task DeadLetter_TerminalEvidenceIsBoundedAndTransportSecretsAreAbsent()
    {
        var publication = CreatePublication();
        publication.TryClaim("worker", Now, TimeSpan.FromMinutes(1));
        publication.BeginAttempt("worker", Now);
        publication.MarkDeadLettered("worker", "reconciliation-window-expired", Now.AddMinutes(1));
        publication.MarkDeadLettered(
            "ignored-after-terminal",
            "reconciliation-window-expired",
            Now.AddMinutes(2));

        await Assert.That(publication.Status)
            .IsEqualTo(OutboundWebhookPublicationStatus.DeadLettered);
        await Assert.That(publication.FailureCode).IsEqualTo("reconciliation-window-expired");
        await Assert.That(publication.DeadLetteredAt).IsEqualTo(Now.AddMinutes(1));
        await Assert.That(() =>
                CreatePublication().TryClaim("x", Now, TimeSpan.FromMinutes(11)))
            .Throws<ArgumentOutOfRangeException>();

        var bounded = CreatePublication();
        bounded.TryClaim("worker", Now, TimeSpan.FromMinutes(1));
        bounded.BeginAttempt("worker", Now);
        await Assert.That(() => bounded.MarkDeadLettered(
                "worker",
                new string('x', OutboundWebhookPublication.MaximumFailureCodeLength + 1),
                Now))
            .Throws<ArgumentException>();

        var publicNames = typeof(OutboundWebhookPublication)
            .GetMembers()
            .Select(member => member.Name)
            .ToArray();
        foreach (var forbiddenFragment in new[]
                 {
                     "Endpoint",
                     "Secret",
                     "ApiKey",
                     "ResponseBody"
                 })
        {
            await Assert.That(publicNames.Any(name =>
                    name.Contains(forbiddenFragment, StringComparison.OrdinalIgnoreCase)))
                .IsFalse();
        }

        await Assert.That(publicNames.Where(name => name.StartsWith("Payload", StringComparison.Ordinal)))
            .IsEquivalentTo(new[] { "PayloadHash", "PayloadLength" });
    }

    [Test]
    public async Task PartnerApplicationMapping_StoresOnlyOpaqueProviderIdentity()
    {
        var application = PartnerWebhookApplication.Create(
            Id(5),
            Id(2),
            "app_opaque",
            Now);

        await Assert.That(application.PartnerAccountId).IsEqualTo(Id(2));
        await Assert.That(application.ProviderApplicationReference).IsEqualTo("app_opaque");
        var publicNames = typeof(PartnerWebhookApplication)
            .GetMembers()
            .Select(member => member.Name)
            .ToArray();
        foreach (var forbiddenFragment in new[] { "Endpoint", "Secret", "ApiKey", "Response" })
        {
            await Assert.That(publicNames.Any(name =>
                    name.Contains(forbiddenFragment, StringComparison.OrdinalIgnoreCase)))
                .IsFalse();
        }
    }

    private static OutboundWebhookPublication CreatePublication() =>
        OutboundWebhookPublication.Create(
            Id(1),
            Id(2),
            Id(3),
            "client_onboarding_order",
            Id(4),
            "onboarding-event:019b1234",
            "client_onboarding.accepted",
            1,
            new string('a', 64),
            512,
            Now);

    private static Guid Id(byte value)
    {
        Span<byte> bytes = stackalloc byte[16];
        bytes[0] = 0x01;
        bytes[1] = 0x9B;
        bytes[2] = 0x12;
        bytes[3] = 0x34;
        bytes[4] = 0x56;
        bytes[5] = value;
        bytes[6] = 0x70;
        bytes[7] = 0x00;
        bytes[8] = 0x80;
        bytes[9] = 0x00;
        bytes[15] = value;
        return new Guid(bytes, bigEndian: true);
    }
}
