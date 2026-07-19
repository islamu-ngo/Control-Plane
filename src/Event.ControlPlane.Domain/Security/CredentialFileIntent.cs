// ABOUTME: Models crash-recoverable cleanup for one protected credential file reference.
// ABOUTME: Keeps only opaque references, bounded lease evidence, and secret-free failure codes.

using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Security;

public sealed class CredentialFileIntent
{
    public const int MaximumReferenceLength = 500;
    public const int MaximumClaimOwnerLength = 200;
    public const int MaximumFailureCodeLength = 100;
    public static readonly TimeSpan MaximumLease = TimeSpan.FromMinutes(10);

    private CredentialFileIntent()
    {
        CredentialReference = null!;
    }

    private CredentialFileIntent(
        Guid id,
        CredentialFileKind kind,
        CredentialFileIntentPurpose purpose,
        string credentialReference,
        DateTimeOffset createdAt,
        DateTimeOffset dueAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        if (!Enum.IsDefined(purpose))
        {
            throw new ArgumentOutOfRangeException(nameof(purpose));
        }

        Kind = kind;
        Purpose = purpose;
        CredentialReference = RequireReference(kind, credentialReference);
        CreatedAt = UtcTime.Require(createdAt, nameof(createdAt));
        UtcTime.RequireNotBefore(dueAt, CreatedAt, nameof(dueAt));
        DueAt = dueAt;
        Status = CredentialFileIntentStatus.Pending;
    }

    public Guid Id { get; }
    public CredentialFileKind Kind { get; }
    public CredentialFileIntentPurpose Purpose { get; private set; }
    public string CredentialReference { get; }
    public CredentialFileIntentStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset DueAt { get; private set; }
    public int AttemptCount { get; private set; }
    public string? ClaimOwner { get; private set; }
    public DateTimeOffset? ClaimedAt { get; private set; }
    public DateTimeOffset? ClaimExpiresAt { get; private set; }
    public string? LastFailureCode { get; private set; }

    public static CredentialFileIntent CreateStaged(
        Guid id,
        CredentialFileKind kind,
        string credentialReference,
        DateTimeOffset createdAt,
        DateTimeOffset cleanupDueAt) =>
        new(
            id,
            kind,
            CredentialFileIntentPurpose.Staged,
            credentialReference,
            createdAt,
            cleanupDueAt);

    public static CredentialFileIntent CreateStaged(
        CredentialFileKind kind,
        string credentialReference,
        DateTimeOffset createdAt,
        DateTimeOffset cleanupDueAt) =>
        CreateStaged(
            DomainIdentity.New(),
            kind,
            credentialReference,
            createdAt,
            cleanupDueAt);

    public static CredentialFileIntent CreateDelete(
        Guid id,
        CredentialFileKind kind,
        string credentialReference,
        DateTimeOffset createdAt) =>
        new(
            id,
            kind,
            CredentialFileIntentPurpose.Delete,
            credentialReference,
            createdAt,
            createdAt);

    public static CredentialFileIntent CreateDelete(
        CredentialFileKind kind,
        string credentialReference,
        DateTimeOffset createdAt) =>
        CreateDelete(
            DomainIdentity.New(),
            kind,
            credentialReference,
            createdAt);

    public void EnsureBindable(DateTimeOffset bindingAt)
    {
        UtcTime.RequireNotBefore(bindingAt, CreatedAt, nameof(bindingAt));
        if (Purpose != CredentialFileIntentPurpose.Staged
            || Status != CredentialFileIntentStatus.Pending
            || bindingAt >= DueAt)
        {
            throw new InvalidOperationException("Only an unclaimed staged credential can be bound.");
        }
    }

    public void RequestCleanup(DateTimeOffset requestedAt)
    {
        UtcTime.RequireNotBefore(requestedAt, CreatedAt, nameof(requestedAt));
        if (Status == CredentialFileIntentStatus.Claimed)
        {
            throw new InvalidOperationException("A claimed credential cleanup cannot be rescheduled.");
        }

        Purpose = CredentialFileIntentPurpose.Delete;
        DueAt = requestedAt;
        LastFailureCode = null;
    }

    public bool TryClaim(
        string claimOwner,
        DateTimeOffset claimedAt,
        TimeSpan leaseDuration)
    {
        var owner = DomainGuard.Required(
            claimOwner,
            MaximumClaimOwnerLength,
            nameof(claimOwner));
        UtcTime.RequireNotBefore(claimedAt, CreatedAt, nameof(claimedAt));
        if (leaseDuration <= TimeSpan.Zero || leaseDuration > MaximumLease)
        {
            throw new ArgumentOutOfRangeException(nameof(leaseDuration));
        }

        if (DueAt > claimedAt
            || Status == CredentialFileIntentStatus.Claimed && ClaimExpiresAt > claimedAt)
        {
            return false;
        }

        Purpose = CredentialFileIntentPurpose.Delete;
        Status = CredentialFileIntentStatus.Claimed;
        ClaimOwner = owner;
        ClaimedAt = claimedAt;
        ClaimExpiresAt = claimedAt.Add(leaseDuration);
        return true;
    }

    public void EnsureClaimOwner(string claimOwner, DateTimeOffset changedAt)
    {
        UtcTime.RequireNotBefore(changedAt, ClaimedAt ?? CreatedAt, nameof(changedAt));
        if (Status != CredentialFileIntentStatus.Claimed
            || !string.Equals(ClaimOwner, claimOwner, StringComparison.Ordinal)
            || ClaimExpiresAt <= changedAt)
        {
            throw new InvalidOperationException("The credential cleanup claim is not owned by this worker.");
        }
    }

    public void RecordFailure(
        string claimOwner,
        string failureCode,
        DateTimeOffset failedAt,
        DateTimeOffset retryAt)
    {
        EnsureClaimOwner(claimOwner, failedAt);
        UtcTime.RequireNotBefore(retryAt, failedAt, nameof(retryAt));
        if (retryAt == failedAt)
        {
            throw new ArgumentOutOfRangeException(nameof(retryAt));
        }

        AttemptCount = checked(AttemptCount + 1);
        LastFailureCode = DomainGuard.Required(
            failureCode,
            MaximumFailureCodeLength,
            nameof(failureCode));
        Status = CredentialFileIntentStatus.Pending;
        DueAt = retryAt;
        ClaimOwner = null;
        ClaimedAt = null;
        ClaimExpiresAt = null;
    }

    private static string RequireReference(CredentialFileKind kind, string value)
    {
        var normalized = DomainGuard.Required(value, MaximumReferenceLength, nameof(value));
        var prefix = kind switch
        {
            CredentialFileKind.Connector => "connector:",
            CredentialFileKind.Machine => "machine:",
            CredentialFileKind.DeploymentBootstrap => "deployment-bootstrap:",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        if (!normalized.StartsWith(prefix, StringComparison.Ordinal)
            || !Guid.TryParseExact(normalized.AsSpan(prefix.Length), "N", out var id)
            || id.Version != 7)
        {
            throw new ArgumentException("A kind-matched UUIDv7 credential reference is required.", nameof(value));
        }

        return normalized;
    }
}
