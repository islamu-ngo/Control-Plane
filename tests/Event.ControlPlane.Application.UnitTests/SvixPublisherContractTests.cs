// ABOUTME: Verifies the provider-named Application boundary for Svix publication and reconciliation.
// ABOUTME: Locks exact private primitives, explicit outcomes, and the single publisher interface.

using Event.ControlPlane.Application.Webhooks;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class SvixPublisherContractTests
{
    [Test]
    public async Task PublishRequest_CarriesOnlyOpaqueIdentityExactBytesAndRetention()
    {
        var eventId = Guid.CreateVersion7();
        ReadOnlyMemory<byte> payload = "{\"eventType\":\"client_onboarding.accepted\"}"u8.ToArray();
        var request = new SvixPublishRequest(
            "app_opaque",
            eventId,
            "client_onboarding.accepted",
            payload,
            eventId.ToString("D"),
            TimeSpan.FromDays(30));
        var reconcile = new SvixReconcileRequest("app_opaque", eventId);

        await Assert.That(request.ApplicationReference).IsEqualTo("app_opaque");
        await Assert.That(request.EventId).IsEqualTo(eventId);
        await Assert.That(request.EventType).IsEqualTo("client_onboarding.accepted");
        await Assert.That(request.Payload.Span.SequenceEqual(payload.Span)).IsTrue();
        await Assert.That(request.IdempotencyKey).IsEqualTo(eventId.ToString("D"));
        await Assert.That(request.Retention).IsEqualTo(TimeSpan.FromDays(30));
        await Assert.That(reconcile.ApplicationReference).IsEqualTo("app_opaque");
        await Assert.That(reconcile.EventId).IsEqualTo(eventId);
    }

    [Test]
    public async Task Results_DistinguishPublishAndReconciliationOutcomes()
    {
        await Assert.That(Enum.GetValues<SvixPublishOutcome>()).IsEquivalentTo(
            [
                SvixPublishOutcome.Created,
                SvixPublishOutcome.AlreadyCreated,
                SvixPublishOutcome.Unavailable,
                SvixPublishOutcome.PermanentFailure,
                SvixPublishOutcome.Ambiguous
            ]);
        await Assert.That(Enum.GetValues<SvixReconciliationOutcome>()).IsEquivalentTo(
            [
                SvixReconciliationOutcome.Found,
                SvixReconciliationOutcome.NotFound,
                SvixReconciliationOutcome.Unavailable,
                SvixReconciliationOutcome.PermanentFailure
            ]);

        var publish = new SvixPublishResult(SvixPublishOutcome.Created, "msg_opaque", null);
        var reconciliation = new SvixReconciliationResult(
            SvixReconciliationOutcome.Found,
            "msg_opaque",
            null);

        await Assert.That(publish.MessageReference).IsEqualTo("msg_opaque");
        await Assert.That(reconciliation.MessageReference).IsEqualTo("msg_opaque");
    }

    [Test]
    public async Task ProviderBoundary_ExposesOnlyMessageApplicationAndPortalOperations()
    {
        string[] methods = typeof(ISvixMessagePublisher)
            .GetMethods()
            .Select(method => method.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();

        await Assert.That(methods).IsEquivalentTo([
            "PublishAsync",
            "ReconcileAsync",
            "EnsureApplicationAsync",
            "CreatePortalAccessAsync"
        ]);
    }

    [Test]
    public async Task AmbiguousAcceptance_ReusesIdenticalRequestOnlyAfterAbsentLookup()
    {
        var eventId = Guid.CreateVersion7();
        var request = new SvixPublishRequest(
            "app_opaque",
            eventId,
            "client_onboarding.accepted",
            "{}"u8.ToArray(),
            eventId.ToString("D"),
            TimeSpan.FromDays(30));
        var ambiguousAt = new DateTimeOffset(2026, 7, 15, 12, 0, 0, TimeSpan.Zero);
        var deadline = SvixAmbiguousAcceptanceContract.GetReconcileUntil(ambiguousAt);

        var found = SvixAmbiguousAcceptanceContract.Decide(
            request,
            SvixReconciliationOutcome.Found,
            ambiguousAt.AddMinutes(1),
            deadline);
        var absent = SvixAmbiguousAcceptanceContract.Decide(
            request,
            SvixReconciliationOutcome.NotFound,
            ambiguousAt.AddMinutes(2),
            deadline);
        var unavailable = SvixAmbiguousAcceptanceContract.Decide(
            request,
            SvixReconciliationOutcome.Unavailable,
            ambiguousAt.AddMinutes(3),
            deadline);

        await Assert.That(deadline).IsEqualTo(ambiguousAt.AddHours(12));
        await Assert.That(found.Action)
            .IsEqualTo(SvixAmbiguousReconciliationAction.MarkPublished);
        await Assert.That(found.PublishRequest).IsNull();
        await Assert.That(absent.Action)
            .IsEqualTo(SvixAmbiguousReconciliationAction.RetryIdenticalPublish);
        await Assert.That(absent.PublishRequest).IsSameReferenceAs(request);
        await Assert.That(unavailable.Action)
            .IsEqualTo(SvixAmbiguousReconciliationAction.RetryLookup);
        await Assert.That(unavailable.PublishRequest).IsNull();
    }

    [Test]
    public async Task AmbiguousAcceptance_DeadLettersAtDeadlineOrPermanentFailure()
    {
        var eventId = Guid.CreateVersion7();
        var request = new SvixPublishRequest(
            "app_opaque",
            eventId,
            "client_onboarding.accepted",
            "{}"u8.ToArray(),
            eventId.ToString("D"),
            TimeSpan.FromDays(30));
        var ambiguousAt = new DateTimeOffset(2026, 7, 15, 12, 0, 0, TimeSpan.Zero);
        var deadline = SvixAmbiguousAcceptanceContract.GetReconcileUntil(ambiguousAt);

        var permanent = SvixAmbiguousAcceptanceContract.Decide(
            request,
            SvixReconciliationOutcome.PermanentFailure,
            ambiguousAt.AddMinutes(1),
            deadline);
        var expired = SvixAmbiguousAcceptanceContract.Decide(
            request,
            SvixReconciliationOutcome.NotFound,
            deadline,
            deadline);

        await Assert.That(permanent.Action)
            .IsEqualTo(SvixAmbiguousReconciliationAction.DeadLetter);
        await Assert.That(expired.Action)
            .IsEqualTo(SvixAmbiguousReconciliationAction.DeadLetter);
        await Assert.That(expired.PublishRequest).IsNull();
    }
}
