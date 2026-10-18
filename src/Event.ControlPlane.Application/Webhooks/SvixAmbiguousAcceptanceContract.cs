// ABOUTME: Defines the bounded same-identity decision contract for ambiguous Svix acceptance.
// ABOUTME: Requires lookup before identical retry and dead-letters unresolved work after twelve hours.

namespace Event.ControlPlane.Application.Webhooks;

public enum SvixAmbiguousReconciliationAction
{
    MarkPublished,
    RetryLookup,
    RetryIdenticalPublish,
    DeadLetter
}

public sealed record SvixAmbiguousReconciliationDecision(
    SvixAmbiguousReconciliationAction Action,
    SvixPublishRequest? PublishRequest);

public static class SvixAmbiguousAcceptanceContract
{
    public static readonly TimeSpan MaximumAutomatedReconciliationAge = TimeSpan.FromHours(12);
    public static readonly TimeSpan MaximumProviderCallDuration = TimeSpan.FromSeconds(30);
    public const int MaximumProviderCallsPerClaim = 2;
    public static readonly TimeSpan ClaimLease = TimeSpan.FromTicks(
        MaximumProviderCallDuration.Ticks * MaximumProviderCallsPerClaim * 2);

    public static DateTimeOffset GetReconcileUntil(DateTimeOffset ambiguousAt)
    {
        RequireUtc(ambiguousAt, nameof(ambiguousAt));
        return ambiguousAt.Add(MaximumAutomatedReconciliationAge);
    }

    public static SvixAmbiguousReconciliationDecision Decide(
        SvixPublishRequest originalRequest,
        SvixReconciliationOutcome outcome,
        DateTimeOffset checkedAt,
        DateTimeOffset reconcileUntil)
    {
        ArgumentNullException.ThrowIfNull(originalRequest);
        RequireUtc(checkedAt, nameof(checkedAt));
        RequireUtc(reconcileUntil, nameof(reconcileUntil));

        if (checkedAt >= reconcileUntil)
        {
            return new(SvixAmbiguousReconciliationAction.DeadLetter, null);
        }

        if (outcome == SvixReconciliationOutcome.Found)
        {
            return new(SvixAmbiguousReconciliationAction.MarkPublished, null);
        }

        if (outcome == SvixReconciliationOutcome.PermanentFailure)
        {
            return new(SvixAmbiguousReconciliationAction.DeadLetter, null);
        }

        return outcome switch
        {
            SvixReconciliationOutcome.NotFound => new(
                SvixAmbiguousReconciliationAction.RetryIdenticalPublish,
                originalRequest),
            SvixReconciliationOutcome.Unavailable => new(
                SvixAmbiguousReconciliationAction.RetryLookup,
                null),
            _ => throw new ArgumentOutOfRangeException(nameof(outcome))
        };
    }

    private static void RequireUtc(DateTimeOffset value, string parameterName)
    {
        if (value.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("Timestamp must be UTC.", parameterName);
        }
    }
}
