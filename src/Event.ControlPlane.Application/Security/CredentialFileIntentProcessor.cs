// ABOUTME: Reclaims expired staged credentials and durably applies requested file deletions.
// ABOUTME: Uses lease fencing, bounded retry evidence, and secret-free audit records across replicas.

using System.Security.Cryptography;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Observability;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Security;

namespace Event.ControlPlane.Application.Security;

public sealed class CredentialFileIntentProcessor(
    ICredentialFileIntentRepository intents,
    IConnectorCredentialStore connectorStore,
    IMachineCredentialStore machineStore,
    IDeploymentBootstrapSecretStore deploymentBootstrapStore,
    IUnitOfWork unitOfWork,
    IAuditWriter auditWriter,
    IUuidGenerator uuidGenerator,
    IClock clock)
{
    public static readonly TimeSpan ClaimLease = TimeSpan.FromMinutes(2);
    public const int InitialRetryDelaySeconds = 5;
    public const int MaximumRetryDelaySeconds = 300;

    public async Task<int> ProcessDueAsync(
        string claimOwner,
        int maximumCount,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(claimOwner)
            || claimOwner.Length > CredentialFileIntent.MaximumClaimOwnerLength)
        {
            throw new ArgumentException("A bounded cleanup worker identity is required.", nameof(claimOwner));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumCount);
        var due = await intents.ListDueAsync(clock.UtcNow, maximumCount, cancellationToken);
        ControlPlaneTelemetry.RecordBacklog("credential-file-cleanup", due.Count);
        var processed = 0;
        foreach (var candidate in due)
        {
            if (await ProcessOneAsync(candidate.Id, claimOwner, cancellationToken))
            {
                processed++;
            }
        }

        return processed;
    }

    private async Task<bool> ProcessOneAsync(
        Guid intentId,
        string claimOwner,
        CancellationToken cancellationToken)
    {
        CredentialFileIntent? claimed;
        try
        {
            claimed = await unitOfWork.ExecuteInTransactionAsync(
                async token =>
                {
                    var current = await intents.ReloadAsync(intentId, token);
                    return current is not null
                        && current.TryClaim(claimOwner, clock.UtcNow, ClaimLease)
                            ? current
                            : null;
                },
                cancellationToken);
        }
        catch (UnitOfWorkConcurrencyException)
        {
            return false;
        }

        if (claimed is null)
        {
            return false;
        }

        if (await intents.IsReferenceBoundAsync(
                claimed.Kind,
                claimed.CredentialReference,
                cancellationToken))
        {
            await RecordFailureAsync(
                claimed,
                claimOwner,
                "credential_reference_still_bound",
                cancellationToken);
            return false;
        }

        try
        {
            await DeleteAsync(claimed, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or CryptographicException
            or KeyNotFoundException)
        {
            await RecordFailureAsync(
                claimed,
                claimOwner,
                "credential_file_store_unavailable",
                cancellationToken);
            return false;
        }

        await unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                var current = await intents.ReloadAsync(intentId, token)
                    ?? throw new InvalidOperationException("The claimed credential intent is unavailable.");
                current.EnsureClaimOwner(claimOwner, clock.UtcNow);
                intents.Remove(current);
                await AppendAuditAsync(
                    current,
                    "credential-file.deleted",
                    AuditOutcome.Succeeded,
                    token);
            },
            cancellationToken);
        ControlPlaneTelemetry.RecordCredentialFileIntent(claimed.Kind.ToString(), "deleted");
        return true;
    }

    private Task DeleteAsync(
        CredentialFileIntent intent,
        CancellationToken cancellationToken) => intent.Kind switch
    {
        CredentialFileKind.Connector => connectorStore.RevokeAsync(
            new ConnectorCredentialReference(intent.CredentialReference),
            cancellationToken),
        CredentialFileKind.Machine => machineStore.RevokeAsync(
            new MachineCredentialReference(intent.CredentialReference),
            cancellationToken),
        CredentialFileKind.DeploymentBootstrap => deploymentBootstrapStore.RevokeAsync(
            new DeploymentBootstrapCredentialReference(intent.CredentialReference),
            cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(intent))
    };

    private async Task RecordFailureAsync(
        CredentialFileIntent claimed,
        string claimOwner,
        string failureCode,
        CancellationToken cancellationToken)
    {
        await unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                var current = await intents.ReloadAsync(claimed.Id, token)
                    ?? throw new InvalidOperationException("The claimed credential intent is unavailable.");
                var failedAt = clock.UtcNow;
                var exponent = Math.Min(current.AttemptCount, 6);
                var delaySeconds = Math.Min(
                    MaximumRetryDelaySeconds,
                    InitialRetryDelaySeconds * (1 << exponent));
                current.RecordFailure(
                    claimOwner,
                    failureCode,
                    failedAt,
                    failedAt.AddSeconds(delaySeconds));
                await AppendAuditAsync(
                    current,
                    "credential-file.cleanup-failed",
                    AuditOutcome.Failed,
                    token);
            },
            cancellationToken);
        ControlPlaneTelemetry.RecordCredentialFileIntent(claimed.Kind.ToString(), "failed");
    }

    private Task AppendAuditAsync(
        CredentialFileIntent intent,
        string action,
        AuditOutcome outcome,
        CancellationToken cancellationToken) =>
        auditWriter.AppendAsync(
            AuditEntry.Create(
                uuidGenerator.New(),
                AuditActorKind.Service,
                "credential-file-cleanup-worker",
                action,
                "credential-file-intent",
                intent.Id.ToString("D"),
                outcome,
                intent.Id.ToString("N"),
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["kind"] = intent.Kind.ToString(),
                    ["purpose"] = intent.Purpose.ToString(),
                    ["attemptCount"] = intent.AttemptCount.ToString(
                        System.Globalization.CultureInfo.InvariantCulture)
                },
                clock.UtcNow),
            cancellationToken);
}
