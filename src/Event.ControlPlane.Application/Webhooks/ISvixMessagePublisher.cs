// ABOUTME: Defines the sole provider-named Application boundary for Svix messages, applications, and portal access.
// ABOUTME: Carries exact private bytes, opaque references, and scoped portal evidence without transport types.

namespace Event.ControlPlane.Application.Webhooks;

public sealed record SvixPublishRequest(
    string ApplicationReference,
    Guid EventId,
    string EventType,
    ReadOnlyMemory<byte> Payload,
    string IdempotencyKey,
    TimeSpan Retention);

public sealed record SvixReconcileRequest(
    string ApplicationReference,
    Guid EventId);

public enum SvixPublishOutcome
{
    Created,
    AlreadyCreated,
    Unavailable,
    PermanentFailure,
    Ambiguous
}

public enum SvixReconciliationOutcome
{
    Found,
    NotFound,
    Unavailable,
    PermanentFailure
}

public sealed record SvixPublishResult(
    SvixPublishOutcome Outcome,
    string? MessageReference,
    string? FailureCode);

public sealed record SvixReconciliationResult(
    SvixReconciliationOutcome Outcome,
    string? MessageReference,
    string? FailureCode);

public sealed record SvixEnsureApplicationRequest(
    Guid PartnerAccountId,
    string StableUid,
    string DisplayName,
    string IdempotencyKey);

public enum SvixApplicationOutcome
{
    Ready,
    Unavailable,
    PermanentFailure
}

public sealed record SvixApplicationResult(
    SvixApplicationOutcome Outcome,
    string? ApplicationReference,
    string? FailureCode);

public sealed record SvixPortalAccessRequest(
    string ApplicationReference,
    TimeSpan ExpiresIn,
    IReadOnlyList<string> Capabilities);

public enum SvixPortalAccessOutcome
{
    Created,
    Unavailable,
    PermanentFailure
}

public sealed record SvixPortalAccessResult(
    SvixPortalAccessOutcome Outcome,
    Uri? Url,
    string? FailureCode);

public interface ISvixMessagePublisher
{
    Task<SvixPublishResult> PublishAsync(
        SvixPublishRequest request,
        CancellationToken cancellationToken);

    Task<SvixReconciliationResult> ReconcileAsync(
        SvixReconcileRequest request,
        CancellationToken cancellationToken);

    Task<SvixApplicationResult> EnsureApplicationAsync(
        SvixEnsureApplicationRequest request,
        CancellationToken cancellationToken);

    Task<SvixPortalAccessResult> CreatePortalAccessAsync(
        SvixPortalAccessRequest request,
        CancellationToken cancellationToken);
}
