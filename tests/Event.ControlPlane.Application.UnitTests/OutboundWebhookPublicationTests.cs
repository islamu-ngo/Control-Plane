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
            .IsEquivalentTo(new[] { "PayloadHash", "PayloadLength", "PayloadPurgedAt" });
    }

    [Test]
    public async Task DeadLetterOperatorActions_PreserveIdentityAndFenceRetryFromResolve()
    {
        var publication = CreatePublication();
        publication.TryClaim("worker", Now, TimeSpan.FromMinutes(1));
        publication.BeginAttempt("worker", Now);
        publication.MarkPublishAcceptancePending("worker", "app_opaque", Now, Now.AddHours(12));
        publication.MarkDeadLettered("worker", "svix_attempts_exhausted", Now.AddMinutes(1));

        publication.RequestOperatorRetry(Now.AddMinutes(2), Now.AddHours(12).AddMinutes(2));

        await Assert.That(publication.Status).IsEqualTo(OutboundWebhookPublicationStatus.Ambiguous);
        await Assert.That(publication.NextAttemptAt).IsEqualTo(Now.AddMinutes(2));
        await Assert.That(publication.EventId).IsEqualTo(Id(1));
        await Assert.That(publication.IdempotencyKey).IsEqualTo("onboarding-event:019b1234");
        await Assert.That(publication.PayloadHash).IsEqualTo(new string('a', 64));
        await Assert.That(publication.PayloadLength).IsEqualTo(512);
        await Assert.That(publication.DeadLetteredAt).IsEqualTo(Now.AddMinutes(1));
        await Assert.That(publication.FailureCode).IsEqualTo("svix_attempts_exhausted");
        await Assert.That(() => publication.Resolve(
                Id(9),
                "Handled outside the provider.",
                Now.AddMinutes(3)))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task Resolve_RecordsBoundedOperatorAndReasonExactlyOnce()
    {
        var publication = CreatePublication();
        publication.TryClaim("worker", Now, TimeSpan.FromMinutes(1));
        publication.BeginAttempt("worker", Now);
        publication.MarkDeadLettered("worker", "svix_application_missing", Now.AddMinutes(1));

        publication.Resolve(Id(9), "No endpoint is required for this event.", Now.AddMinutes(2));

        await Assert.That(publication.ResolvedByOperatorAccountId).IsEqualTo(Id(9));
        await Assert.That(publication.ResolutionReason)
            .IsEqualTo("No endpoint is required for this event.");
        await Assert.That(publication.ResolvedAt).IsEqualTo(Now.AddMinutes(2));
        await Assert.That(() => publication.Resolve(Id(8), "Changed", Now.AddMinutes(3)))
            .Throws<InvalidOperationException>();
        await Assert.That(() => publication.RequestOperatorRetry(
                Now.AddMinutes(3),
                Now.AddHours(12).AddMinutes(3)))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task PayloadRetention_UsesInclusiveThirtyDayBoundaryAndKeepsFingerprint()
    {
        var publication = CreatePublication();
        publication.TryClaim("worker", Now, TimeSpan.FromMinutes(1));
        publication.BeginAttempt("worker", Now);
        publication.MarkPublished("worker", "app_opaque", "msg_opaque", Now.AddMinutes(1));

        await Assert.That(publication.TryMarkPayloadPurged(
            Now.AddDays(30).AddMinutes(1).AddTicks(-1),
            TimeSpan.FromDays(30))).IsFalse();
        await Assert.That(publication.TryMarkPayloadPurged(
            Now.AddDays(30).AddMinutes(1),
            TimeSpan.FromDays(30))).IsTrue();
        await Assert.That(publication.PayloadPurgedAt)
            .IsEqualTo(Now.AddDays(30).AddMinutes(1));
        await Assert.That(publication.PayloadHash).IsEqualTo(new string('a', 64));
        await Assert.That(publication.PayloadLength).IsEqualTo(512);
        await Assert.That(publication.ProviderMessageReference).IsEqualTo("msg_opaque");
        await Assert.That(publication.TryMarkPayloadPurged(
            Now.AddDays(31),
            TimeSpan.FromDays(30))).IsFalse();
    }

    [Test]
    public async Task PayloadRetention_NeverPurgesUnresolvedDeadLetterOrEligibleWork()
    {
        foreach (var publication in PublicationsInNonPurgeableStates())
        {
            await Assert.That(publication.TryMarkPayloadPurged(
                Now.AddDays(90),
                TimeSpan.FromDays(30))).IsFalse();
            await Assert.That(publication.PayloadPurgedAt).IsNull();
        }

        var resolved = CreatePublication();
        resolved.TryClaim("worker", Now, TimeSpan.FromMinutes(1));
        resolved.BeginAttempt("worker", Now);
        resolved.MarkDeadLettered("worker", "svix_rejected", Now.AddMinutes(1));
        resolved.Resolve(Id(9), "Reviewed and closed.", Now.AddMinutes(2));

        await Assert.That(resolved.TryMarkPayloadPurged(
            Now.AddDays(30).AddMinutes(1),
            TimeSpan.FromDays(30))).IsFalse();
        await Assert.That(resolved.TryMarkPayloadPurged(
            Now.AddDays(30).AddMinutes(2),
            TimeSpan.FromDays(30))).IsTrue();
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

    [Test]
    public async Task CorrelationAndTraceParent_AreBoundedAtTheDomainBoundary()
    {
        const string traceParent = "00-0123456789abcdef0123456789abcdef-0123456789abcdef-01";
        OutboundWebhookPublication publication = CreatePublication("business-correlation", traceParent);

        await Assert.That(publication.CorrelationId).IsEqualTo("business-correlation");
        await Assert.That(publication.TraceParent).IsEqualTo(traceParent);
        await Assert.That(() => CreatePublication(string.Empty, null)).Throws<ArgumentException>();
        await Assert.That(() => CreatePublication(new string('x', 201), null)).Throws<ArgumentException>();
        await Assert.That(() => CreatePublication("correlation", "not-a-trace-parent"))
            .Throws<ArgumentException>();
    }

    private static OutboundWebhookPublication CreatePublication(
        string correlationId = "correlation-publication",
        string? traceParent = null) =>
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
            correlationId,
            traceParent,
            Now);

    private static IReadOnlyList<OutboundWebhookPublication> PublicationsInNonPurgeableStates()
    {
        var pending = CreatePublication();
        var claimed = CreatePublication();
        claimed.TryClaim("worker", Now, TimeSpan.FromMinutes(1));
        var retry = CreatePublication();
        retry.TryClaim("worker", Now, TimeSpan.FromMinutes(1));
        retry.BeginAttempt("worker", Now);
        retry.MarkRetryableFailure("worker", "svix_unavailable", Now, Now.AddMinutes(1));
        var ambiguous = CreatePublication();
        ambiguous.TryClaim("worker", Now, TimeSpan.FromMinutes(1));
        ambiguous.BeginAttempt("worker", Now);
        ambiguous.MarkAmbiguous(
            "worker",
            "app_opaque",
            "svix_ambiguous",
            Now,
            Now.AddMinutes(1),
            Now.AddHours(12));
        var deadLettered = CreatePublication();
        deadLettered.TryClaim("worker", Now, TimeSpan.FromMinutes(1));
        deadLettered.BeginAttempt("worker", Now);
        deadLettered.MarkDeadLettered("worker", "svix_rejected", Now.AddMinutes(1));
        return [pending, claimed, retry, ambiguous, deadLettered];
    }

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
