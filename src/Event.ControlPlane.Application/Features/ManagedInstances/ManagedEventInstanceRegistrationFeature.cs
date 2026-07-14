// ABOUTME: Registers managed Event instances through one-time challenges and retry-safe directional credentials.
// ABOUTME: Keeps raw secrets callback-scoped while persisting only protected references, fingerprints, and receipts.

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
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.ManagedInstances;

public static class EventManagementContract
{
    public const string ApiVersion = "1.0";
    public const string EventToControlPlaneScope = "event-instance:register";
    public const string ControlPlaneReadScope = "event-management:read";
    public const string ControlPlaneWriteScope = "event-management:write";
    public const string ManagedModeEnvironmentVariable = "CONTROL_PLANE_MANAGED_MODE";
    public const string ControlPlaneUrlEnvironmentVariable = "CONTROL_PLANE_URL";
    public const string ManagedInstanceIdEnvironmentVariable = "CONTROL_PLANE_INSTANCE_ID";
    public const string RegistrationTokenEnvironmentVariable = "CONTROL_PLANE_REGISTRATION_TOKEN";
    public static readonly TimeSpan MaximumCredentialLifetime = TimeSpan.FromDays(365);
}

public sealed record ManagedInstanceRegistrationChallengeView(
    Guid ManagedEventInstanceId,
    string RegistrationToken,
    DateTimeOffset ExpiresAt);

public sealed record ManagedInstanceCredentialInput(
    string KeyId,
    string Secret,
    IReadOnlyList<string> Scopes,
    DateTime ExpiresAt);

public sealed record ManagedInstanceRegistrationAcknowledgement(
    Guid ManagedInstanceId,
    Guid RegistrationAttemptId,
    string RegistrationState,
    Uri ManagementEndpoint,
    bool Replay);

public sealed record IssueManagedInstanceRegistrationChallengeCommand(Guid ManagedEventInstanceId)
    : IRequest<CommandResult<ManagedInstanceRegistrationChallengeView>>, IAuthorizedRequest;

public sealed record CompleteManagedInstanceRegistrationCommand(
    Guid ManagedEventInstanceId,
    Guid RegistrationAttemptId,
    Guid EventInstanceId,
    string RegistrationToken,
    string RequestHash,
    string ManagementApiVersion,
    string EventVersion,
    EventDeploymentMode DeploymentMode,
    ManagedInstanceCredentialInput EventToControlPlaneCredential,
    ManagedInstanceCredentialInput ControlPlaneToEventCredential)
    : IRequest<CommandResult<ManagedInstanceRegistrationAcknowledgement>>;

public sealed class IssueManagedInstanceRegistrationChallengeCommandHandler(
    ActivePartnerManagedInstanceAccess access,
    IRegistrationChallengeRepository registrationChallenges,
    IUnitOfWork unitOfWork,
    IUuidGenerator uuidGenerator,
    IClock clock,
    ICurrentActor currentActor,
    IRequestContext requestContext,
    IAuditWriter auditWriter)
    : IRequestHandler<
        IssueManagedInstanceRegistrationChallengeCommand,
        CommandResult<ManagedInstanceRegistrationChallengeView>>
{
    public async Task<CommandResult<ManagedInstanceRegistrationChallengeView>> Handle(
        IssueManagedInstanceRegistrationChallengeCommand request,
        CancellationToken cancellationToken)
    {
        await new IssueManagedInstanceRegistrationChallengeCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var context = await access.GetInstanceContextAsync(
            request.ManagedEventInstanceId,
            cancellationToken);
        if (!context.IsSuccess)
        {
            return CommandResult<ManagedInstanceRegistrationChallengeView>.Failed(context.Error!);
        }

        if (context.Value!.Instance.RegistrationState != InstanceRegistrationState.Pending)
        {
            return Failed<ManagedInstanceRegistrationChallengeView>(
                "managed_event_instance_already_registered",
                ApplicationErrorCategory.Conflict,
                "Only pending managed Event instances can receive a registration challenge.");
        }

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var tokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        var now = clock.UtcNow;
        var challenge = RegistrationChallenge.CreateSha256(
            uuidGenerator.New(),
            context.Value.Instance.DeploymentId,
            context.Value.Instance.Id,
            tokenHash,
            maximumAttempts: 5,
            now,
            now.Add(RegistrationChallenge.MaximumLifetime));

        var result = await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var active = await registrationChallenges.GetActiveByInstanceIdAsync(
                    request.ManagedEventInstanceId,
                    transactionCancellationToken);
                if (active is not null && active.ExpiresAt > now)
                {
                    return Failed<ManagedInstanceRegistrationChallengeView>(
                        "registration_challenge_active",
                        ApplicationErrorCategory.Conflict,
                        "An unexpired registration challenge already exists for this instance.");
                }

                active?.Expire(now);
                await registrationChallenges.AddAsync(challenge, transactionCancellationToken);
                await auditWriter.AppendAsync(
                    AuditEntry.Create(
                        uuidGenerator.New(),
                        AuditActorKind.HumanOperator,
                        currentActor.Subject
                            ?? throw new InvalidOperationException("The operator subject is unavailable."),
                        "managed-event-instance.registration-challenge-issued",
                        "managed-event-instance",
                        request.ManagedEventInstanceId.ToString("D"),
                        AuditOutcome.Succeeded,
                        requestContext.CorrelationId,
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["challengeId"] = challenge.Id.ToString("D"),
                            ["expiresAt"] = challenge.ExpiresAt.ToString("O")
                        },
                        now),
                    transactionCancellationToken);
                return CommandResult<ManagedInstanceRegistrationChallengeView>.Succeeded(
                    new(request.ManagedEventInstanceId, token, challenge.ExpiresAt));
            },
            cancellationToken);

        ControlPlaneTelemetry.RecordRegistration(
            "challenge-issued",
            result.IsSuccess ? "succeeded" : "rejected");
        return result;
    }

    private static CommandResult<T> Failed<T>(
        string code,
        ApplicationErrorCategory category,
        string message) =>
        CommandResult<T>.Failed(new ApplicationError(code, category, message));
}

public sealed class CompleteManagedInstanceRegistrationCommandHandler(
    IManagedEventInstanceRepository managedInstances,
    IRegistrationChallengeRepository registrationChallenges,
    IMachineCredentialMetadataRepository machineCredentials,
    IMachineCredentialStore credentialStore,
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
        if (instance.MatchesRegistrationReceipt(request.RegistrationAttemptId, request.RequestHash))
        {
            ControlPlaneTelemetry.RecordRegistration("completed", "replayed");
            return CommandResult<ManagedInstanceRegistrationAcknowledgement>.Succeeded(
                Acknowledgement(instance, request.RegistrationAttemptId, managementEndpoint, replay: true));
        }

        if (instance.RegistrationState != InstanceRegistrationState.Pending)
        {
            return Failed(
                "registration_receipt_conflict",
                ApplicationErrorCategory.Conflict,
                "The managed Event instance was registered by a different attempt.");
        }

        if (request.DeploymentMode != instance.EventDeploymentMode)
        {
            return Failed(
                "event_deployment_mode_mismatch",
                ApplicationErrorCategory.Conflict,
                "The Event deployment mode does not match the managed instance contract.");
        }

        var contractError = ValidateContract(request, clock.UtcNow);
        if (contractError is not null)
        {
            return CommandResult<ManagedInstanceRegistrationAcknowledgement>.Failed(contractError);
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

        var now = clock.UtcNow;
        var candidateHash = SHA256.HashData(Encoding.UTF8.GetBytes(request.RegistrationToken));
        if (challenge.TryConsume(candidateHash, now) != RegistrationChallengeResult.Consumed)
        {
            await unitOfWork.ExecuteInTransactionAsync(
                transactionCancellationToken =>
                {
                    if (challenge.Status == RegistrationChallengeStatus.AttemptsExhausted)
                    {
                        challenge.RequestBootstrapSecretCleanup(
                            RegistrationChallengeCleanupReason.AttemptsExhausted,
                            now);
                    }

                    return auditWriter.AppendAsync(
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
        MachineCredentialReference eventToControlPlaneReference;
        MachineCredentialReference controlPlaneToEventReference;
        try
        {
            eventToControlPlaneReference = await credentialStore.StoreAsync(
                request.EventToControlPlaneCredential.Secret.AsMemory(),
                cancellationToken);
            try
            {
                controlPlaneToEventReference = await credentialStore.StoreAsync(
                    request.ControlPlaneToEventCredential.Secret.AsMemory(),
                    cancellationToken);
            }
            catch
            {
                await credentialStore.RevokeAsync(eventToControlPlaneReference, CancellationToken.None);
                throw;
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Failed(
                "machine_credential_store_unavailable",
                ApplicationErrorCategory.Dependency,
                "The machine credential store is unavailable.");
        }

        var eventToControlPlane = MachineCredentialMetadata.Create(
            uuidGenerator.New(),
            instance.Id,
            MachineCredentialDirection.EventToControlPlane,
            request.EventToControlPlaneCredential.KeyId,
            eventToControlPlaneReference.Value,
            eventToControlPlaneFingerprint,
            request.EventToControlPlaneCredential.Scopes,
            now,
            request.EventToControlPlaneCredential.ExpiresAt);
        var controlPlaneToEvent = MachineCredentialMetadata.Create(
            uuidGenerator.New(),
            instance.Id,
            MachineCredentialDirection.ControlPlaneToEvent,
            request.ControlPlaneToEventCredential.KeyId,
            controlPlaneToEventReference.Value,
            controlPlaneToEventFingerprint,
            request.ControlPlaneToEventCredential.Scopes,
            now,
            request.ControlPlaneToEventCredential.ExpiresAt);

        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                await machineCredentials.AddAsync(eventToControlPlane, transactionCancellationToken);
                await machineCredentials.AddAsync(controlPlaneToEvent, transactionCancellationToken);
                instance.Register(
                    managementEndpoint,
                    request.EventInstanceId,
                    request.EventVersion,
                    request.ManagementApiVersion,
                    request.RegistrationAttemptId,
                    request.RequestHash,
                    now);
                instance.RecordCompatibility(
                    request.EventVersion,
                    InstanceCompatibilityState.Compatible,
                    now);
                challenge.RequestBootstrapSecretCleanup(
                    RegistrationChallengeCleanupReason.Consumed,
                    now);
                await auditWriter.AppendAsync(
                    RegistrationAudit(
                        challenge.Id,
                        instance.Id,
                        request.RegistrationAttemptId,
                        AuditOutcome.Succeeded,
                        "managed-event-instance.registered",
                        now),
                    transactionCancellationToken);
            },
            cancellationToken);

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
            return Error(
                "machine_credential_expiry_invalid",
                ApplicationErrorCategory.Validation,
                "Machine credential expiry must be future-dated and bounded.");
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

    private static ApplicationError Error(
        string code,
        ApplicationErrorCategory category,
        string message) =>
        new(code, category, message);

    private static CommandResult<ManagedInstanceRegistrationAcknowledgement> Failed(
        string code,
        ApplicationErrorCategory category,
        string message) =>
        CommandResult<ManagedInstanceRegistrationAcknowledgement>.Failed(Error(code, category, message));
}

internal sealed class IssueManagedInstanceRegistrationChallengeCommandValidator
    : AbstractValidator<IssueManagedInstanceRegistrationChallengeCommand>
{
    public IssueManagedInstanceRegistrationChallengeCommandValidator()
    {
        RuleFor(request => request.ManagedEventInstanceId).Must(value => value.Version == 7);
    }
}

internal sealed class CompleteManagedInstanceRegistrationCommandValidator
    : AbstractValidator<CompleteManagedInstanceRegistrationCommand>
{
    public CompleteManagedInstanceRegistrationCommandValidator()
    {
        RuleFor(request => request.ManagedEventInstanceId).Must(value => value.Version == 7);
        RuleFor(request => request.RegistrationAttemptId).Must(value => value.Version == 7);
        RuleFor(request => request.EventInstanceId).Must(value => value.Version == 7);
        RuleFor(request => request.RegistrationToken).NotEmpty().MaximumLength(256);
        RuleFor(request => request.RequestHash).Must(IsSha256);
        RuleFor(request => request.ManagementApiVersion).NotEmpty().MaximumLength(50);
        RuleFor(request => request.EventVersion).NotEmpty().MaximumLength(100);
        RuleFor(request => request.DeploymentMode).IsInEnum();
        RuleFor(request => request.EventToControlPlaneCredential).NotNull().SetValidator(new CredentialValidator());
        RuleFor(request => request.ControlPlaneToEventCredential).NotNull().SetValidator(new CredentialValidator());
    }

    private static bool IsSha256(string value) =>
        value is { Length: 64 }
        && value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    private sealed class CredentialValidator : AbstractValidator<ManagedInstanceCredentialInput>
    {
        public CredentialValidator()
        {
            RuleFor(credential => credential.KeyId).NotEmpty().MaximumLength(64);
            RuleFor(credential => credential.Secret).NotEmpty().MaximumLength(512);
            RuleFor(credential => credential.Scopes).NotNull().Must(scopes => scopes.Count is > 0 and <= 5);
            RuleFor(credential => credential.ExpiresAt).Must(value => value.Kind == DateTimeKind.Utc);
        }
    }
}
