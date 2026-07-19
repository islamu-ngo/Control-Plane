// ABOUTME: Issues deployment-secret-backed bootstrap proofs and atomically claims the first Owner.
// ABOUTME: Keeps identity in Keycloak, plaintext proofs in transit only, and closure permanently in Domain state.

using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Security;

namespace Event.ControlPlane.Application.Features.Initialization;

public enum BootstrapProofIssueStatus
{
    Issued,
    Closed,
    InvalidSecret,
    Conflict
}

public enum BootstrapClaimStatus
{
    Claimed,
    AlreadyClaimed,
    Closed,
    Invalid,
    Expired,
    Consumed,
    Conflict
}

public enum BootstrapSecretRotationStatus
{
    Rotated,
    Closed,
    InvalidSecret,
    Conflict
}

public sealed record BootstrapProofIssueResult(
    BootstrapProofIssueStatus Status,
    string? Proof = null,
    DateTimeOffset? ExpiresAt = null);

public sealed record BootstrapClaimResult(BootstrapClaimStatus Status, Guid? OperatorAccountId = null);

public sealed class ControlPlaneBootstrapService(
    ICurrentActor currentActor,
    IControlPlaneInitializationRepository initializationRepository,
    IOperatorAccountRepository operatorAccounts,
    IBootstrapProofRepository proofs,
    IDeploymentBootstrapSecretStore deploymentSecretStore,
    CredentialFileIntentCoordinator credentialIntents,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    private const int ProofByteLength = 32;
    private const int MaximumDeploymentSecretLength = 512;

    public async Task<bool> IsOpenAsync(CancellationToken cancellationToken)
    {
        RequireAuthenticatedHuman();
        var initialization = await initializationRepository.GetAsync(cancellationToken)
            ?? throw new InvalidOperationException("Control Plane initialization state is unavailable.");
        return !initialization.IsClosed;
    }

    public async Task<BootstrapProofIssueResult> IssueProofAsync(
        ReadOnlyMemory<char> deploymentSecret,
        CancellationToken cancellationToken)
    {
        var actor = RequireAuthenticatedHuman();
        if (deploymentSecret.IsEmpty || deploymentSecret.Length > MaximumDeploymentSecretLength)
        {
            return new BootstrapProofIssueResult(BootstrapProofIssueStatus.InvalidSecret);
        }

        return await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var initialization = await initializationRepository.GetForUpdateAsync(
                    transactionCancellationToken);
                if (initialization.IsClosed)
                {
                    return new BootstrapProofIssueResult(BootstrapProofIssueStatus.Closed);
                }

                var account = await operatorAccounts.GetByIdAsync(
                    actor.OperatorAccountId,
                    transactionCancellationToken);
                if (account is null
                    || account.Status != OperatorAccountStatus.Pending
                    || !account.KeycloakSubject.Equals(actor.Subject, StringComparison.Ordinal))
                {
                    return new BootstrapProofIssueResult(BootstrapProofIssueStatus.Conflict);
                }

                var secretMatches = await deploymentSecretStore.UseAsync(
                    new DeploymentBootstrapCredentialReference(
                        initialization.DeploymentSecretCredentialReference),
                    (storedSecret, _) => Task.FromResult(
                        FixedTimeSecretEquals(deploymentSecret.Span, storedSecret.Span)),
                    transactionCancellationToken);
                if (!secretMatches)
                {
                    return new BootstrapProofIssueResult(BootstrapProofIssueStatus.InvalidSecret);
                }

                var issuedAt = clock.UtcNow;
                var expiresAt = issuedAt.Add(BootstrapProof.Lifetime);
                var randomBytes = RandomNumberGenerator.GetBytes(ProofByteLength);
                try
                {
                    var plaintextProof = Convert.ToHexStringLower(randomBytes);
                    var proofHash = SHA256.HashData(Encoding.UTF8.GetBytes(plaintextProof));
                    var proof = BootstrapProof.CreateSha256(
                        proofHash,
                        actor.Subject,
                        issuedAt,
                        expiresAt);
                    await proofs.AddAsync(proof, transactionCancellationToken);
                    return new BootstrapProofIssueResult(
                        BootstrapProofIssueStatus.Issued,
                        plaintextProof,
                        expiresAt);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(randomBytes);
                }
            },
            cancellationToken);
    }

    public Task<BootstrapClaimResult> ClaimFirstOwnerAsync(
        ReadOnlyMemory<char> plaintextProof,
        CancellationToken cancellationToken)
    {
        var actor = RequireAuthenticatedHuman();
        var proofHash = HashProof(plaintextProof.Span);
        return unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var initialization = await initializationRepository.GetForUpdateAsync(
                    transactionCancellationToken);
                if (initialization.IsClosed)
                {
                    return initialization.ClosedByOperatorAccountId == actor.OperatorAccountId
                        ? new BootstrapClaimResult(
                            BootstrapClaimStatus.AlreadyClaimed,
                            actor.OperatorAccountId)
                        : new BootstrapClaimResult(BootstrapClaimStatus.Closed);
                }

                var account = await operatorAccounts.GetByIdAsync(
                    actor.OperatorAccountId,
                    transactionCancellationToken);
                if (account is null
                    || account.Status != OperatorAccountStatus.Pending
                    || !account.KeycloakSubject.Equals(actor.Subject, StringComparison.Ordinal))
                {
                    return new BootstrapClaimResult(BootstrapClaimStatus.Conflict);
                }

                var proof = await proofs.GetByHashForUpdateAsync(
                    proofHash,
                    transactionCancellationToken);
                if (proof is null)
                {
                    return new BootstrapClaimResult(BootstrapClaimStatus.Invalid);
                }

                var now = clock.UtcNow;
                var consumption = proof.TryConsume(proofHash, actor.Subject, now);
                if (consumption != BootstrapProofConsumptionResult.Succeeded)
                {
                    return new BootstrapClaimResult(consumption switch
                    {
                        BootstrapProofConsumptionResult.Expired => BootstrapClaimStatus.Expired,
                        BootstrapProofConsumptionResult.Consumed => BootstrapClaimStatus.Consumed,
                        _ => BootstrapClaimStatus.Invalid
                    });
                }

                account.Activate([OperatorRole.Owner], now);
                initialization.Close(account.Id, now);
                return new BootstrapClaimResult(BootstrapClaimStatus.Claimed, account.Id);
            },
            cancellationToken);
    }

    public async Task<BootstrapSecretRotationStatus> RotateDeploymentSecretAsync(
        ReadOnlyMemory<char> currentSecret,
        ReadOnlyMemory<char> replacementSecret,
        CancellationToken cancellationToken)
    {
        var actor = RequireAuthenticatedHuman();
        if (!IsBoundedSecret(currentSecret) || !IsBoundedSecret(replacementSecret))
        {
            return BootstrapSecretRotationStatus.InvalidSecret;
        }

        var candidateReference = deploymentSecretStore.ReserveReference();
        var preparation = await unitOfWork.ExecuteInTransactionAsync<(
            BootstrapSecretRotationStatus Status,
            DeploymentBootstrapCredentialReference? PreviousReference,
            Guid? IntentId)>(
            async transactionCancellationToken =>
            {
                var initialization = await initializationRepository.GetForUpdateAsync(
                    transactionCancellationToken);
                if (initialization.IsClosed)
                {
                    return (BootstrapSecretRotationStatus.Closed, null, null);
                }

                var account = await operatorAccounts.GetByIdAsync(
                    actor.OperatorAccountId,
                    transactionCancellationToken);
                if (account is null
                    || account.Status != OperatorAccountStatus.Pending
                    || !account.KeycloakSubject.Equals(actor.Subject, StringComparison.Ordinal))
                {
                    return (BootstrapSecretRotationStatus.Conflict, null, null);
                }

                var activeReference = new DeploymentBootstrapCredentialReference(
                    initialization.DeploymentSecretCredentialReference);
                var secretMatches = await deploymentSecretStore.UseAsync(
                    activeReference,
                    (storedSecret, _) => Task.FromResult(
                        FixedTimeSecretEquals(currentSecret.Span, storedSecret.Span)),
                    transactionCancellationToken);
                if (!secretMatches)
                {
                    var replacementAlreadyActive = await deploymentSecretStore.UseAsync(
                        activeReference,
                        (storedSecret, _) => Task.FromResult(
                            FixedTimeSecretEquals(replacementSecret.Span, storedSecret.Span)),
                        transactionCancellationToken);
                    return replacementAlreadyActive
                        ? (BootstrapSecretRotationStatus.Rotated, null, null)
                        : (BootstrapSecretRotationStatus.InvalidSecret, null, null);
                }

                var staged = await credentialIntents.StageInCurrentTransactionAsync(
                    CredentialFileKind.DeploymentBootstrap,
                    candidateReference.Value,
                    transactionCancellationToken);
                return (BootstrapSecretRotationStatus.Rotated, activeReference, staged.Id);
            },
            cancellationToken);
        if (preparation.PreviousReference is not { } previousReference
            || preparation.IntentId is not { } intentId)
        {
            return preparation.Status;
        }

        try
        {
            await deploymentSecretStore.StoreAsync(
                candidateReference,
                replacementSecret,
                cancellationToken);
        }
        catch
        {
            await credentialIntents.AbandonBestEffortAsync([intentId]);
            throw;
        }

        try
        {
            var completion = await unitOfWork.ExecuteInTransactionAsync<(
                BootstrapSecretRotationStatus Status,
                bool BoundCandidate)>(
                async transactionCancellationToken =>
                {
                    var initialization = await initializationRepository.GetForUpdateAsync(
                        transactionCancellationToken);
                    if (initialization.IsClosed)
                    {
                        return (BootstrapSecretRotationStatus.Closed, false);
                    }

                    var account = await operatorAccounts.GetByIdAsync(
                        actor.OperatorAccountId,
                        transactionCancellationToken);
                    if (account is null
                        || account.Status != OperatorAccountStatus.Pending
                        || !account.KeycloakSubject.Equals(actor.Subject, StringComparison.Ordinal))
                    {
                        return (BootstrapSecretRotationStatus.Conflict, false);
                    }

                    if (!string.Equals(
                            initialization.DeploymentSecretCredentialReference,
                            previousReference.Value,
                            StringComparison.Ordinal))
                    {
                        var activeReference = new DeploymentBootstrapCredentialReference(
                            initialization.DeploymentSecretCredentialReference);
                        var replacementAlreadyActive = await deploymentSecretStore.UseAsync(
                            activeReference,
                            (storedSecret, _) => Task.FromResult(
                                FixedTimeSecretEquals(replacementSecret.Span, storedSecret.Span)),
                            transactionCancellationToken);
                        return replacementAlreadyActive
                            ? (BootstrapSecretRotationStatus.Rotated, false)
                            : (BootstrapSecretRotationStatus.Conflict, false);
                    }

                    initialization.ReplaceDeploymentSecretCredentialReference(
                        candidateReference.Value,
                        clock.UtcNow);
                    await credentialIntents.BindInCurrentTransactionAsync(
                        intentId,
                        transactionCancellationToken);
                    await credentialIntents.QueueDeleteInCurrentTransactionAsync(
                        CredentialFileKind.DeploymentBootstrap,
                        previousReference.Value,
                        transactionCancellationToken);
                    return (BootstrapSecretRotationStatus.Rotated, true);
                },
                cancellationToken);
            if (!completion.BoundCandidate)
            {
                await credentialIntents.AbandonBestEffortAsync([intentId]);
            }

            return completion.Status;
        }
        catch (Exception exception) when (exception is not TransactionCommitUnknownException)
        {
            await credentialIntents.AbandonBestEffortAsync([intentId]);
            throw;
        }
    }

    private (Guid OperatorAccountId, string Subject) RequireAuthenticatedHuman()
    {
        if (!currentActor.IsAuthenticated
            || currentActor.Kind != CurrentActorKind.HumanOperator
            || currentActor.OperatorAccountId is not { Version: 7 } operatorAccountId
            || string.IsNullOrWhiteSpace(currentActor.Subject)
            || currentActor.Subject.Length > 200)
        {
            throw new UnauthorizedAccessException("An authenticated Keycloak human subject is required.");
        }

        return (operatorAccountId, currentActor.Subject);
    }

    private static byte[] HashProof(ReadOnlySpan<char> plaintextProof)
    {
        if (plaintextProof.Length != ProofByteLength * 2)
        {
            return SHA256.HashData([]);
        }

        var proofBytes = EncodeUtf8(plaintextProof);
        try
        {
            return SHA256.HashData(proofBytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(proofBytes);
        }
    }

    private static bool IsBoundedSecret(ReadOnlyMemory<char> secret) =>
        !secret.IsEmpty && secret.Length <= MaximumDeploymentSecretLength;

    private static bool FixedTimeSecretEquals(
        ReadOnlySpan<char> candidate,
        ReadOnlySpan<char> expected)
    {
        var candidateBytes = EncodeUtf8(candidate);
        var expectedBytes = EncodeUtf8(expected);
        var candidateHash = SHA256.HashData(candidateBytes);
        var expectedHash = SHA256.HashData(expectedBytes);
        try
        {
            return CryptographicOperations.FixedTimeEquals(candidateHash, expectedHash);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(candidateBytes);
            CryptographicOperations.ZeroMemory(expectedBytes);
            CryptographicOperations.ZeroMemory(candidateHash);
            CryptographicOperations.ZeroMemory(expectedHash);
        }
    }

    private static byte[] EncodeUtf8(ReadOnlySpan<char> value)
    {
        var bytes = new byte[Encoding.UTF8.GetByteCount(value)];
        Encoding.UTF8.GetBytes(value, bytes);
        return bytes;
    }
}
