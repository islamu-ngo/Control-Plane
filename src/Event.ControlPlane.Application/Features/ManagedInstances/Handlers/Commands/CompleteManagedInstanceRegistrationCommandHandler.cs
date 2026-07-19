// ABOUTME: Completes managed-instance registration with retry-safe directional credentials.
// ABOUTME: Keeps raw secrets callback-scoped while persisting protected references and receipts.

using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Observability;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Registration;
using Event.ControlPlane.Domain.Security;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.ManagedInstances;
public sealed class CompleteManagedInstanceRegistrationCommandHandler(
    IManagedEventInstanceRepository managedInstances,
    IRegistrationChallengeRepository registrationChallenges,
    IMachineCredentialMetadataRepository machineCredentials,
    IMachineCredentialStore credentialStore,
    CredentialFileIntentCoordinator credentialIntents,
    IUnitOfWork unitOfWork,
    IUuidGenerator uuidGenerator,
    IClock clock,
    IRequestContext requestContext,
    IAuditWriter auditWriter)
    : IRequestHandler<
        CompleteManagedInstanceRegistrationCommand,
        CommandResult<ManagedInstanceRegistrationAcknowledgement>>
{
    public async Task<CommandResult<ManagedInstanceRegistrationAcknowledgement>> Handle(
        CompleteManagedInstanceRegistrationCommand request,
        CancellationToken cancellationToken)
    {
        await new CompleteManagedInstanceRegistrationCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var instance = await managedInstances.GetByIdAsync(
            request.ManagedEventInstanceId,
            cancellationToken);
        if (instance is null)
        {
            return Failed(
                "managed_event_instance_not_found",
                ApplicationErrorCategory.NotFound,
                "The managed Event instance was not found.");
        }

        var managementEndpoint = new Uri(instance.PublicEndpoint, "/api/management/");
        bool hasRegistrationReceipt = instance.RegistrationState != InstanceRegistrationState.Pending;
        var contractError = ValidateContract(request, clock.UtcNow);
        if (contractError is not null)
        {
            return hasRegistrationReceipt
                ? InvalidConsumedReplay()
                : CommandResult<ManagedInstanceRegistrationAcknowledgement>.Failed(contractError);
        }

        var now = clock.UtcNow;
        var candidateHash = SHA256.HashData(Encoding.UTF8.GetBytes(request.RegistrationToken));
        if (hasRegistrationReceipt)
        {
            var replayChallenge = await registrationChallenges.GetAuthenticatableByInstanceIdAsync(
                request.ManagedEventInstanceId,
                cancellationToken);
            if (instance.MatchesRegistrationReceipt(request.RegistrationAttemptId, request.RequestHash)
                && IsConsumedTokenMatch(replayChallenge, candidateHash))
            {
                ControlPlaneTelemetry.RecordRegistration("completed", "replayed");
                return CommandResult<ManagedInstanceRegistrationAcknowledgement>.Succeeded(
                    Acknowledgement(instance, request.RegistrationAttemptId, managementEndpoint, replay: true));
            }

            return InvalidConsumedReplay();
        }

        if (request.DeploymentMode != instance.EventDeploymentMode)
        {
            return Failed(
                "event_deployment_mode_mismatch",
                ApplicationErrorCategory.Conflict,
                "The Event deployment mode does not match the managed instance contract.");
        }

        var challenge = await registrationChallenges.GetActiveByInstanceIdAsync(
            request.ManagedEventInstanceId,
            cancellationToken);
        if (challenge is null)
        {
            return Failed(
                "registration_challenge_invalid",
                ApplicationErrorCategory.Authentication,
                "The registration challenge is invalid or no longer active.");
        }

        if (!challenge.IsAuthenticatable(candidateHash, now))
        {
            await unitOfWork.ExecuteInTransactionAsync(
                async transactionCancellationToken =>
                {
                    challenge = await registrationChallenges.ReloadAsync(
                        challenge.Id,
                        transactionCancellationToken)
                        ?? throw new InvalidOperationException("The registration challenge could not be reloaded.");
                    challenge.TryConsume(candidateHash, now);
                    if (challenge.Status == RegistrationChallengeStatus.AttemptsExhausted)
                    {
                        challenge.RequestBootstrapSecretCleanup(
                            RegistrationChallengeCleanupReason.AttemptsExhausted,
                            now);
                    }

                    await auditWriter.AppendAsync(
                        RegistrationAudit(
                            challenge.Id,
                            request.ManagedEventInstanceId,
                            request.RegistrationAttemptId,
                            AuditOutcome.Denied,
                            "managed-event-instance.registration-denied",
                            now),
                        transactionCancellationToken);
                },
                cancellationToken);
            return Failed(
                "registration_challenge_invalid",
                ApplicationErrorCategory.Authentication,
                "The registration challenge is invalid or no longer active.");
        }

        var eventToControlPlaneFingerprint = Fingerprint(request.EventToControlPlaneCredential.Secret);
        var controlPlaneToEventFingerprint = Fingerprint(request.ControlPlaneToEventCredential.Secret);
        var eventToControlPlaneReference = credentialStore.ReserveReference();
        var controlPlaneToEventReference = credentialStore.ReserveReference();
        IReadOnlyList<CredentialFileIntent> stagedIntents = await credentialIntents.StageAsync(
            [
                (CredentialFileKind.Machine, eventToControlPlaneReference.Value),
                (CredentialFileKind.Machine, controlPlaneToEventReference.Value)
            ],
            cancellationToken);
        try
        {
            await credentialStore.StoreAsync(
                eventToControlPlaneReference,
                request.EventToControlPlaneCredential.Secret.AsMemory(),
                cancellationToken);
            await credentialStore.StoreAsync(
                controlPlaneToEventReference,
                request.ControlPlaneToEventCredential.Secret.AsMemory(),
                cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await credentialIntents.AbandonBestEffortAsync(stagedIntents.Select(intent => intent.Id));
            return Failed(
                "machine_credential_store_unavailable",
                ApplicationErrorCategory.Dependency,
                "The machine credential store is unavailable.");
        }

        var eventToControlPlaneId = uuidGenerator.New();
        var controlPlaneToEventId = uuidGenerator.New();

        RegistrationCompletion completion;
        try
        {
            completion = await unitOfWork.ExecuteInTransactionAsync(
                async transactionCancellationToken =>
                {
                    instance = await managedInstances.ReloadAsync(instance.Id, transactionCancellationToken)
                        ?? throw new InvalidOperationException("The managed Event instance could not be reloaded.");
                    challenge = await registrationChallenges.ReloadAsync(
                        challenge.Id,
                        transactionCancellationToken)
                        ?? throw new InvalidOperationException("The registration challenge could not be reloaded.");
                    managementEndpoint = new Uri(instance.PublicEndpoint, "/api/management/");
                    var completionNow = clock.UtcNow;
                    if (instance.RegistrationState != InstanceRegistrationState.Pending)
                    {
                        return instance.MatchesRegistrationReceipt(
                                request.RegistrationAttemptId,
                                request.RequestHash)
                            && IsConsumedTokenMatch(challenge, candidateHash)
                                ? RegistrationCompletion.Replayed
                                : RegistrationCompletion.Rejected;
                    }

                    if (ValidateContract(request, completionNow) is not null)
                    {
                        return RegistrationCompletion.CredentialExpired;
                    }

                    if (challenge.TryConsume(candidateHash, completionNow)
                        != RegistrationChallengeResult.Consumed)
                    {
                        await auditWriter.AppendAsync(
                            RegistrationAudit(
                                challenge.Id,
                                request.ManagedEventInstanceId,
                                request.RegistrationAttemptId,
                                AuditOutcome.Denied,
                                "managed-event-instance.registration-denied",
                                completionNow),
                            transactionCancellationToken);
                        return RegistrationCompletion.Rejected;
                    }

                    var eventToControlPlane = MachineCredentialMetadata.Create(
                        eventToControlPlaneId,
                        instance.Id,
                        MachineCredentialDirection.EventToControlPlane,
                        request.EventToControlPlaneCredential.KeyId,
                        eventToControlPlaneReference.Value,
                        eventToControlPlaneFingerprint,
                        request.EventToControlPlaneCredential.Scopes,
                        completionNow,
                        request.EventToControlPlaneCredential.ExpiresAt);
                    var controlPlaneToEvent = MachineCredentialMetadata.Create(
                        controlPlaneToEventId,
                        instance.Id,
                        MachineCredentialDirection.ControlPlaneToEvent,
                        request.ControlPlaneToEventCredential.KeyId,
                        controlPlaneToEventReference.Value,
                        controlPlaneToEventFingerprint,
                        request.ControlPlaneToEventCredential.Scopes,
                        completionNow,
                        request.ControlPlaneToEventCredential.ExpiresAt);
                    await machineCredentials.AddAsync(eventToControlPlane, transactionCancellationToken);
                    await machineCredentials.AddAsync(controlPlaneToEvent, transactionCancellationToken);
                    await credentialIntents.BindInCurrentTransactionAsync(
                        stagedIntents[0].Id,
                        transactionCancellationToken);
                    await credentialIntents.BindInCurrentTransactionAsync(
                        stagedIntents[1].Id,
                        transactionCancellationToken);
                    instance.Register(
                        managementEndpoint,
                        request.EventInstanceId,
                        request.EventVersion,
                        request.ManagementApiVersion,
                        request.RegistrationAttemptId,
                        request.RequestHash,
                        completionNow);
                    instance.RecordCompatibility(
                        request.EventVersion,
                        InstanceCompatibilityState.Compatible,
                        completionNow);
                    challenge.RequestBootstrapSecretCleanup(
                        RegistrationChallengeCleanupReason.Consumed,
                        completionNow);
                    await auditWriter.AppendAsync(
                        RegistrationAudit(
                            challenge.Id,
                            instance.Id,
                            request.RegistrationAttemptId,
                            AuditOutcome.Succeeded,
                            "managed-event-instance.registered",
                            completionNow),
                        transactionCancellationToken);
                    return RegistrationCompletion.Registered;
                },
                cancellationToken);
        }
        catch (UnitOfWorkConcurrencyException)
        {
            await credentialIntents.AbandonBestEffortAsync(stagedIntents.Select(intent => intent.Id));
            return await ResolveConcurrentCompletionAsync(
                request,
                candidateHash,
                cancellationToken);
        }
        catch (Exception exception) when (exception is not TransactionCommitUnknownException)
        {
            await credentialIntents.AbandonBestEffortAsync(stagedIntents.Select(intent => intent.Id));
            throw;
        }

        if (completion != RegistrationCompletion.Registered)
        {
            await credentialIntents.AbandonBestEffortAsync(stagedIntents.Select(intent => intent.Id));
            if (completion == RegistrationCompletion.Replayed)
            {
                ControlPlaneTelemetry.RecordRegistration("completed", "replayed");
                return CommandResult<ManagedInstanceRegistrationAcknowledgement>.Succeeded(
                    Acknowledgement(instance, request.RegistrationAttemptId, managementEndpoint, replay: true));
            }

            if (completion == RegistrationCompletion.CredentialExpired)
            {
                return CommandResult<ManagedInstanceRegistrationAcknowledgement>.Failed(
                    CredentialExpiryError());
            }

            return InvalidConsumedReplay();
        }

        ControlPlaneTelemetry.RecordRegistration("completed", "succeeded");
        return CommandResult<ManagedInstanceRegistrationAcknowledgement>.Succeeded(
            Acknowledgement(instance, request.RegistrationAttemptId, managementEndpoint, replay: false));
    }

    private static ApplicationError? ValidateContract(
        CompleteManagedInstanceRegistrationCommand request,
        DateTimeOffset now)
    {
        if (!string.Equals(request.ManagementApiVersion, EventManagementContract.ApiVersion, StringComparison.Ordinal))
        {
            return Error(
                "management_api_version_incompatible",
                ApplicationErrorCategory.Conflict,
                "The Event management API version is not supported.");
        }

        if (request.EventToControlPlaneCredential.Scopes.Count != 1
            || !request.EventToControlPlaneCredential.Scopes.Contains(
                EventManagementContract.EventToControlPlaneScope,
                StringComparer.Ordinal)
            || request.ControlPlaneToEventCredential.Scopes.Count != 2
            || !request.ControlPlaneToEventCredential.Scopes.Contains(
                EventManagementContract.ControlPlaneReadScope,
                StringComparer.Ordinal)
            || !request.ControlPlaneToEventCredential.Scopes.Contains(
                EventManagementContract.ControlPlaneWriteScope,
                StringComparer.Ordinal))
        {
            return Error(
                "machine_credential_scope_invalid",
                ApplicationErrorCategory.Validation,
                "The directional machine credential scopes do not match the management contract.");
        }

        if (request.EventToControlPlaneCredential.ExpiresAt <= now.UtcDateTime
            || request.ControlPlaneToEventCredential.ExpiresAt <= now.UtcDateTime
            || request.EventToControlPlaneCredential.ExpiresAt > now.Add(EventManagementContract.MaximumCredentialLifetime).UtcDateTime
            || request.ControlPlaneToEventCredential.ExpiresAt > now.Add(EventManagementContract.MaximumCredentialLifetime).UtcDateTime)
        {
            return CredentialExpiryError();
        }

        var currentHash = ComputeRequestHash(request, includeBothExpiries: true);
        var legacyHash = request.EventToControlPlaneCredential.ExpiresAt
                == request.ControlPlaneToEventCredential.ExpiresAt
            ? ComputeRequestHash(request, includeBothExpiries: false)
            : null;
        if (!HashEquals(request.RequestHash, currentHash)
            && (legacyHash is null || !HashEquals(request.RequestHash, legacyHash)))
        {
            return Error(
                "registration_request_hash_invalid",
                ApplicationErrorCategory.Validation,
                "The registration request hash is invalid.");
        }

        return null;
    }

    private static string ComputeRequestHash(
        CompleteManagedInstanceRegistrationCommand request,
        bool includeBothExpiries)
    {
        var values = new List<string>
        {
            request.RegistrationAttemptId.ToString("D"),
            request.ManagedEventInstanceId.ToString("D"),
            request.EventInstanceId.ToString("D"),
            request.ManagementApiVersion,
            request.EventVersion,
            request.DeploymentMode.ToString(),
            request.EventToControlPlaneCredential.KeyId,
            Fingerprint(request.EventToControlPlaneCredential.Secret),
            request.ControlPlaneToEventCredential.KeyId,
            Fingerprint(request.ControlPlaneToEventCredential.Secret),
            request.EventToControlPlaneCredential.ExpiresAt.ToString("O")
        };
        if (includeBothExpiries)
        {
            values.Add(request.ControlPlaneToEventCredential.ExpiresAt.ToString("O"));
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', values))))
            .ToLowerInvariant();
    }

    private AuditEntry RegistrationAudit(
        Guid challengeId,
        Guid instanceId,
        Guid registrationAttemptId,
        AuditOutcome outcome,
        string action,
        DateTimeOffset occurredAt) =>
        AuditEntry.Create(
            uuidGenerator.New(),
            AuditActorKind.Machine,
            $"registration-challenge:{challengeId:D}",
            action,
            "managed-event-instance",
            instanceId.ToString("D"),
            outcome,
            requestContext.CorrelationId,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["challengeId"] = challengeId.ToString("D"),
                ["registrationAttemptId"] = registrationAttemptId.ToString("D")
            },
            occurredAt);

    private static ManagedInstanceRegistrationAcknowledgement Acknowledgement(
        ManagedEventInstance instance,
        Guid registrationAttemptId,
        Uri managementEndpoint,
        bool replay) =>
        new(instance.Id, registrationAttemptId, "Registered", managementEndpoint, replay);

    private static string Fingerprint(string secret) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    private static bool HashEquals(string left, string right)
    {
        var leftBytes = Convert.FromHexString(left);
        var rightBytes = Convert.FromHexString(right);
        return CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
    }

    private static bool IsConsumedTokenMatch(
        RegistrationChallenge? challenge,
        ReadOnlySpan<byte> candidateHash) =>
        challenge is { Status: RegistrationChallengeStatus.Consumed }
        && CryptographicOperations.FixedTimeEquals(candidateHash, challenge.ChallengeHash);

    private async Task<CommandResult<ManagedInstanceRegistrationAcknowledgement>>
        ResolveConcurrentCompletionAsync(
            CompleteManagedInstanceRegistrationCommand request,
            byte[] candidateHash,
            CancellationToken cancellationToken)
    {
        var committedInstance = await managedInstances.GetByIdAsync(
            request.ManagedEventInstanceId,
            cancellationToken);
        var committedChallenge = await registrationChallenges.GetAuthenticatableByInstanceIdAsync(
            request.ManagedEventInstanceId,
            cancellationToken);
        if (committedInstance is not null
            && committedInstance.MatchesRegistrationReceipt(
                request.RegistrationAttemptId,
                request.RequestHash)
            && IsConsumedTokenMatch(committedChallenge, candidateHash))
        {
            ControlPlaneTelemetry.RecordRegistration("completed", "replayed");
            return CommandResult<ManagedInstanceRegistrationAcknowledgement>.Succeeded(
                Acknowledgement(
                    committedInstance,
                    request.RegistrationAttemptId,
                    new Uri(committedInstance.PublicEndpoint, "/api/management/"),
                    replay: true));
        }

        return InvalidConsumedReplay();
    }

    private static ApplicationError Error(
        string code,
        ApplicationErrorCategory category,
        string message) =>
        new(code, category, message);

    private static ApplicationError CredentialExpiryError() =>
        Error(
            "machine_credential_expiry_invalid",
            ApplicationErrorCategory.Validation,
            "Machine credential expiry must be future-dated and bounded.");

    private static CommandResult<ManagedInstanceRegistrationAcknowledgement> Failed(
        string code,
        ApplicationErrorCategory category,
        string message) =>
        CommandResult<ManagedInstanceRegistrationAcknowledgement>.Failed(Error(code, category, message));

    private static CommandResult<ManagedInstanceRegistrationAcknowledgement> InvalidConsumedReplay() =>
        Failed(
            "registration_challenge_invalid",
            ApplicationErrorCategory.Authentication,
            "The registration challenge is invalid or no longer active.");

    private enum RegistrationCompletion
    {
        Registered,
        Replayed,
        Rejected,
        CredentialExpired
    }
}
