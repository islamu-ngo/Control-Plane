// ABOUTME: Models one-time registration challenges and their bootstrap-secret cleanup lifecycle.
// ABOUTME: Stores only fixed-length challenge hashes and enforces bounded attempts and lifetime.

using System.Security.Cryptography;
using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Registration;

public enum RegistrationChallengeStatus
{
    Active,
    Consumed,
    Expired,
    AttemptsExhausted
}

public enum RegistrationChallengeCleanupState
{
    NotRequired,
    Pending,
    Completed
}

public enum RegistrationChallengeCleanupReason
{
    Consumed,
    Expired,
    AttemptsExhausted,
    ParentTerminated
}

public enum RegistrationChallengeResult
{
    Rejected,
    Consumed
}

public sealed class RegistrationChallenge
{
    public const int ChallengeHashLength = 32;
    public const int MaximumAttempts = 10;
    public static readonly TimeSpan MaximumLifetime = TimeSpan.FromMinutes(15);

    private byte[] _challengeHash;

    private RegistrationChallenge()
    {
        _challengeHash = [];
    }

    private RegistrationChallenge(
        Guid id,
        Guid? deploymentId,
        Guid managedEventInstanceId,
        ReadOnlySpan<byte> challengeHash,
        int maximumAttempts,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        DeploymentId = deploymentId is null
            ? null
            : DomainIdentity.RequireVersion7(deploymentId.Value, nameof(deploymentId));
        ManagedEventInstanceId = DomainIdentity.RequireVersion7(
            managedEventInstanceId,
            nameof(managedEventInstanceId));
        if (challengeHash.Length != ChallengeHashLength)
        {
            throw new ArgumentException("A SHA-256 challenge hash is required.", nameof(challengeHash));
        }

        if (maximumAttempts <= 0 || maximumAttempts > MaximumAttempts)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumAttempts));
        }

        CreatedAt = UtcTime.Require(createdAt, nameof(createdAt));
        ExpiresAt = UtcTime.Require(expiresAt, nameof(expiresAt));
        if (ExpiresAt <= CreatedAt || ExpiresAt - CreatedAt > MaximumLifetime)
        {
            throw new ArgumentOutOfRangeException(nameof(expiresAt));
        }

        _challengeHash = challengeHash.ToArray();
        MaximumAllowedAttempts = maximumAttempts;
        Status = RegistrationChallengeStatus.Active;
        CleanupState = RegistrationChallengeCleanupState.NotRequired;
    }

    public Guid Id { get; }
    public Guid? DeploymentId { get; }
    public Guid ManagedEventInstanceId { get; }
    public byte[] ChallengeHash => (byte[])_challengeHash.Clone();
    public int MaximumAllowedAttempts { get; }
    public int AttemptCount { get; private set; }
    public RegistrationChallengeStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset ExpiresAt { get; }
    public DateTimeOffset? ConsumedAt { get; private set; }
    public RegistrationChallengeCleanupState CleanupState { get; private set; }
    public RegistrationChallengeCleanupReason? CleanupReason { get; private set; }
    public DateTimeOffset? CleanupRequestedAt { get; private set; }
    public DateTimeOffset? NextCleanupAttemptAt { get; private set; }
    public DateTimeOffset? CleanupCompletedAt { get; private set; }
    public int CleanupAttemptCount { get; private set; }
    public string? LastCleanupFailureCode { get; private set; }

    public static RegistrationChallenge CreateSha256(
        Guid id,
        Guid? deploymentId,
        Guid managedEventInstanceId,
        ReadOnlySpan<byte> challengeHash,
        int maximumAttempts,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt) =>
        new(
            id,
            deploymentId,
            managedEventInstanceId,
            challengeHash,
            maximumAttempts,
            createdAt,
            expiresAt);

    public void Expire(DateTimeOffset expiredAt)
    {
        UtcTime.RequireNotBefore(expiredAt, CreatedAt, nameof(expiredAt));
        if (Status == RegistrationChallengeStatus.Active && expiredAt >= ExpiresAt)
        {
            Status = RegistrationChallengeStatus.Expired;
        }
    }

    public void RequestBootstrapSecretCleanup(
        RegistrationChallengeCleanupReason reason,
        DateTimeOffset requestedAt)
    {
        if (!Enum.IsDefined(reason))
        {
            throw new ArgumentOutOfRangeException(nameof(reason));
        }

        UtcTime.RequireNotBefore(requestedAt, CreatedAt, nameof(requestedAt));
        if (CleanupState == RegistrationChallengeCleanupState.Completed)
        {
            return;
        }

        EnsureCleanupReasonIsValid(reason, requestedAt);
        if (reason == RegistrationChallengeCleanupReason.ParentTerminated
            && Status == RegistrationChallengeStatus.Active)
        {
            Status = RegistrationChallengeStatus.Expired;
        }

        CleanupState = RegistrationChallengeCleanupState.Pending;
        CleanupReason = reason;
        CleanupRequestedAt ??= requestedAt;
        if (NextCleanupAttemptAt is null || requestedAt < NextCleanupAttemptAt)
        {
            NextCleanupAttemptAt = requestedAt;
        }
    }

    public void RecordBootstrapSecretCleanupFailure(
        RegistrationChallengeCleanupReason reason,
        string failureCode,
        DateTimeOffset attemptedAt,
        DateTimeOffset retryAt)
    {
        UtcTime.RequireNotBefore(attemptedAt, CreatedAt, nameof(attemptedAt));
        UtcTime.RequireNotBefore(retryAt, attemptedAt, nameof(retryAt));
        RequestBootstrapSecretCleanup(reason, attemptedAt);
        if (CleanupState == RegistrationChallengeCleanupState.Completed)
        {
            return;
        }

        CleanupAttemptCount++;
        LastCleanupFailureCode = DomainGuard.Required(failureCode, 100, nameof(failureCode));
        NextCleanupAttemptAt = retryAt;
    }

    public void CompleteBootstrapSecretCleanup(
        RegistrationChallengeCleanupReason reason,
        DateTimeOffset completedAt)
    {
        if (!Enum.IsDefined(reason))
        {
            throw new ArgumentOutOfRangeException(nameof(reason));
        }

        UtcTime.RequireNotBefore(completedAt, CreatedAt, nameof(completedAt));
        if (CleanupState == RegistrationChallengeCleanupState.Completed)
        {
            return;
        }

        EnsureCleanupReasonIsValid(reason, completedAt);
        if ((reason is RegistrationChallengeCleanupReason.Expired
                or RegistrationChallengeCleanupReason.ParentTerminated)
            && Status == RegistrationChallengeStatus.Active)
        {
            Status = RegistrationChallengeStatus.Expired;
        }

        CleanupState = RegistrationChallengeCleanupState.Completed;
        CleanupReason = reason;
        CleanupRequestedAt ??= completedAt;
        CleanupCompletedAt = completedAt;
        NextCleanupAttemptAt = null;
        LastCleanupFailureCode = null;
    }

    public RegistrationChallengeResult TryConsume(
        ReadOnlySpan<byte> candidateHash,
        DateTimeOffset attemptedAt)
    {
        UtcTime.RequireNotBefore(attemptedAt, CreatedAt, nameof(attemptedAt));
        if (Status != RegistrationChallengeStatus.Active)
        {
            return RegistrationChallengeResult.Rejected;
        }

        if (attemptedAt >= ExpiresAt)
        {
            return RegistrationChallengeResult.Rejected;
        }

        bool matches = Matches(candidateHash);

        AttemptCount++;
        if (matches)
        {
            Status = RegistrationChallengeStatus.Consumed;
            ConsumedAt = attemptedAt;
            return RegistrationChallengeResult.Consumed;
        }

        if (AttemptCount >= MaximumAllowedAttempts)
        {
            Status = RegistrationChallengeStatus.AttemptsExhausted;
        }

        return RegistrationChallengeResult.Rejected;
    }

    public bool IsAuthenticatable(
        ReadOnlySpan<byte> candidateHash,
        DateTimeOffset attemptedAt)
    {
        UtcTime.RequireNotBefore(attemptedAt, CreatedAt, nameof(attemptedAt));
        return Status is RegistrationChallengeStatus.Active or RegistrationChallengeStatus.Consumed
            && attemptedAt < ExpiresAt
            && Matches(candidateHash);
    }

    private bool Matches(ReadOnlySpan<byte> candidateHash)
    {
        Span<byte> normalizedCandidate = stackalloc byte[ChallengeHashLength];
        candidateHash[..Math.Min(candidateHash.Length, ChallengeHashLength)].CopyTo(normalizedCandidate);
        return candidateHash.Length == ChallengeHashLength
            & CryptographicOperations.FixedTimeEquals(normalizedCandidate, _challengeHash);
    }

    private void EnsureCleanupReasonIsValid(
        RegistrationChallengeCleanupReason reason,
        DateTimeOffset occurredAt)
    {
        var valid = reason switch
        {
            RegistrationChallengeCleanupReason.Consumed =>
                Status == RegistrationChallengeStatus.Consumed,
            RegistrationChallengeCleanupReason.Expired =>
                occurredAt >= ExpiresAt
                && Status is RegistrationChallengeStatus.Active or RegistrationChallengeStatus.Expired,
            RegistrationChallengeCleanupReason.AttemptsExhausted =>
                Status == RegistrationChallengeStatus.AttemptsExhausted,
            RegistrationChallengeCleanupReason.ParentTerminated => true,
            _ => false
        };
        if (!valid)
        {
            throw new InvalidOperationException(
                "The registration challenge state does not permit the requested bootstrap cleanup.");
        }
    }
}
