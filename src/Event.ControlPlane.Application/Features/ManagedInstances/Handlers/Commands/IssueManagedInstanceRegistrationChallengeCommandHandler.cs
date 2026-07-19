// ABOUTME: Issues one-time registration challenges for pending managed Event instances.
// ABOUTME: Preserves manual validation, bounded challenge lifetime, transactionality, and audit evidence.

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
public sealed class IssueManagedInstanceRegistrationChallengeCommandHandler(
    ActivePartnerManagedInstanceAccess access,
    IManagedEventInstanceRepository managedInstances,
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
        var challengeId = uuidGenerator.New();
        var auditEntryId = uuidGenerator.New();

        var result = await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var instance = await managedInstances.ReloadAsync(
                    request.ManagedEventInstanceId,
                    transactionCancellationToken);
                if (instance is null)
                {
                    return Failed<ManagedInstanceRegistrationChallengeView>(
                        "managed_event_instance_not_found",
                        ApplicationErrorCategory.NotFound,
                        "The managed Event instance was not found.");
                }

                if (instance.RegistrationState != InstanceRegistrationState.Pending)
                {
                    return Failed<ManagedInstanceRegistrationChallengeView>(
                        "managed_event_instance_already_registered",
                        ApplicationErrorCategory.Conflict,
                        "Only pending managed Event instances can receive a registration challenge.");
                }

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
                var challenge = RegistrationChallenge.CreateSha256(
                    challengeId,
                    instance.DeploymentId,
                    instance.Id,
                    tokenHash,
                    maximumAttempts: 5,
                    now,
                    now.Add(RegistrationChallenge.MaximumLifetime));
                await registrationChallenges.AddAsync(challenge, transactionCancellationToken);
                await auditWriter.AppendAsync(
                    AuditEntry.Create(
                        auditEntryId,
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
