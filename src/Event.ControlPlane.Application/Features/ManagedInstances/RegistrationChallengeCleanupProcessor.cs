// ABOUTME: Revokes challenge-ID bootstrap ciphertext before committing durable challenge cleanup state.
// ABOUTME: Retries bounded due batches with redacted audit evidence and idempotent crash recovery.

using System.Security.Cryptography;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Observability;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Registration;

namespace Event.ControlPlane.Application.Features.ManagedInstances;

public sealed class RegistrationChallengeCleanupProcessor(
    IRegistrationChallengeRepository challenges,
    IRegistrationBootstrapSecretStore secretStore,
    IUnitOfWork unitOfWork,
    IAuditWriter auditWriter,
    IUuidGenerator uuidGenerator,
    IClock clock,
    OperationalIncidentReconciler? operationalIncidents = null)
{
    public const int InitialRetryDelaySeconds = 5;
    public const int MaximumRetryDelaySeconds = 300;

    public async Task<int> ProcessDueAsync(
        int maximumCount,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumCount);
        var due = await challenges.ListCleanupDueAsync(
            clock.UtcNow,
            maximumCount,
            cancellationToken);
        ControlPlaneTelemetry.RecordBacklog("registration-cleanup", due.Count);
        var processed = 0;
        foreach (var candidate in due)
        {
            if (await TryCleanupAsync(candidate.Id, null, cancellationToken))
            {
                processed++;
            }
        }

        return processed;
    }

    public async Task<bool> TryCleanupAsync(
        Guid challengeId,
        RegistrationChallengeCleanupReason? requestedReason,
        CancellationToken cancellationToken)
    {
        if (challengeId.Version != 7)
        {
            throw new ArgumentException("A UUIDv7 registration challenge identifier is required.", nameof(challengeId));
        }

        var challenge = await challenges.GetByIdAsync(challengeId, cancellationToken);
        if (challenge is null)
        {
            return false;
        }

        if (challenge.CleanupState == RegistrationChallengeCleanupState.Completed)
        {
            return true;
        }

        var now = clock.UtcNow;
        var reason = challenge.CleanupReason
            ?? requestedReason
            ?? InferCleanupReason(challenge, now);
        if (reason is null)
        {
            return false;
        }

        if (challenge.CleanupState == RegistrationChallengeCleanupState.NotRequired
            && reason != RegistrationChallengeCleanupReason.Expired)
        {
            await unitOfWork.ExecuteInTransactionAsync(
                async transactionCancellationToken =>
                {
                    challenge = await challenges.ReloadAsync(challenge.Id, transactionCancellationToken)
                        ?? throw new InvalidOperationException("The registration challenge could not be reloaded.");
                    challenge.RequestBootstrapSecretCleanup(reason.Value, now);
                },
                cancellationToken);
        }

        if (challenge.NextCleanupAttemptAt is { } nextAttemptAt && nextAttemptAt > now)
        {
            return false;
        }

        try
        {
            await secretStore.RevokeAsync(challenge.Id, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or CryptographicException)
        {
            await RecordFailureAsync(challenge, reason.Value, cancellationToken);
            return false;
        }

        var completedAt = clock.UtcNow;
        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                challenge = await challenges.ReloadAsync(challenge.Id, transactionCancellationToken)
                    ?? throw new InvalidOperationException("The registration challenge could not be reloaded.");
                var completionReason = challenge.CleanupReason ?? reason.Value;
                challenge.CompleteBootstrapSecretCleanup(completionReason, completedAt);
                if (operationalIncidents is not null)
                {
                    await operationalIncidents.ReconcileCleanupBacklogAsync(
                        challenge.ManagedEventInstanceId,
                        cleanupPending: false,
                        completedAt,
                        transactionCancellationToken);
                }
                await AppendAuditAsync(
                    challenge,
                    "managed-event-instance.registration-bootstrap-cleaned",
                    AuditOutcome.Succeeded,
                    completedAt,
                    transactionCancellationToken);
            },
            cancellationToken);
        return true;
    }

    private static RegistrationChallengeCleanupReason? InferCleanupReason(
        RegistrationChallenge challenge,
        DateTimeOffset now) =>
        challenge.Status switch
        {
            RegistrationChallengeStatus.Consumed => RegistrationChallengeCleanupReason.Consumed,
            RegistrationChallengeStatus.AttemptsExhausted =>
                RegistrationChallengeCleanupReason.AttemptsExhausted,
            RegistrationChallengeStatus.Expired => RegistrationChallengeCleanupReason.Expired,
            RegistrationChallengeStatus.Active when now >= challenge.ExpiresAt =>
                RegistrationChallengeCleanupReason.Expired,
            _ => null
        };

    private async Task RecordFailureAsync(
        RegistrationChallenge challenge,
        RegistrationChallengeCleanupReason reason,
        CancellationToken cancellationToken)
    {
        var failedAt = clock.UtcNow;
        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                challenge = await challenges.ReloadAsync(challenge.Id, transactionCancellationToken)
                    ?? throw new InvalidOperationException("The registration challenge could not be reloaded.");
                var exponent = Math.Min(challenge.CleanupAttemptCount, 6);
                var delaySeconds = Math.Min(
                    MaximumRetryDelaySeconds,
                    InitialRetryDelaySeconds * (1 << exponent));
                var failureReason = challenge.CleanupReason ?? reason;
                challenge.RecordBootstrapSecretCleanupFailure(
                    failureReason,
                    "registration_bootstrap_secret_store_unavailable",
                    failedAt,
                    failedAt.AddSeconds(delaySeconds));
                if (operationalIncidents is not null)
                {
                    await operationalIncidents.ReconcileCleanupBacklogAsync(
                        challenge.ManagedEventInstanceId,
                        cleanupPending: true,
                        failedAt,
                        transactionCancellationToken);
                }
                await AppendAuditAsync(
                    challenge,
                    "managed-event-instance.registration-bootstrap-cleanup-failed",
                    AuditOutcome.Failed,
                    failedAt,
                    transactionCancellationToken);
            },
            cancellationToken);
    }

    private Task AppendAuditAsync(
        RegistrationChallenge challenge,
        string action,
        AuditOutcome outcome,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken) =>
        auditWriter.AppendAsync(
            AuditEntry.Create(
                uuidGenerator.New(),
                AuditActorKind.Service,
                "registration-challenge-cleanup-worker",
                action,
                "registration-challenge",
                challenge.Id.ToString("D"),
                outcome,
                challenge.Id.ToString("N"),
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["managedInstanceId"] = challenge.ManagedEventInstanceId.ToString("D"),
                    ["cleanupReason"] = challenge.CleanupReason?.ToString() ?? "unknown",
                    ["cleanupAttemptCount"] = challenge.CleanupAttemptCount.ToString(
                        System.Globalization.CultureInfo.InvariantCulture)
                },
                occurredAt),
            cancellationToken);
}
