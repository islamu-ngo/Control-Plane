// ABOUTME: Refreshes bounded managed-instance version, compatibility, and health observations from Event.
// ABOUTME: Uses only the active Control-Plane-to-Event credential and records immutable snapshot evidence.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Observability;
using Event.ControlPlane.Domain.Registration;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.ManagedInstances;

public sealed record ManagedEventInstanceStatusView(
    Guid ManagedEventInstanceId,
    Guid EventInstanceId,
    EventDeploymentMode DeploymentMode,
    string EventVersion,
    string ManagementApiVersion,
    InstanceCompatibilityState CompatibilityState,
    InstanceHealthState HealthState,
    DateTimeOffset ObservedAt,
    DateTimeOffset RefreshedAt);

public sealed record RefreshManagedEventInstanceStatusCommand(Guid ManagedEventInstanceId)
    : IRequest<CommandResult<ManagedEventInstanceStatusView>>, IAuthorizedRequest;

public sealed class RefreshManagedEventInstanceStatusCommandHandler(
    ActivePartnerManagedInstanceAccess access,
    IManagedEventInstanceRepository managedInstances,
    IMachineCredentialMetadataRepository machineCredentials,
    IEventManagementClient eventManagementClient,
    IInstanceSnapshotRepository snapshots,
    IUnitOfWork unitOfWork,
    IUuidGenerator uuidGenerator,
    IClock clock,
    ICurrentActor currentActor,
    IRequestContext requestContext,
    IAuditWriter auditWriter,
    OperationalIncidentReconciler operationalIncidents)
    : IRequestHandler<
        RefreshManagedEventInstanceStatusCommand,
        CommandResult<ManagedEventInstanceStatusView>>
{
    public async Task<CommandResult<ManagedEventInstanceStatusView>> Handle(
        RefreshManagedEventInstanceStatusCommand request,
        CancellationToken cancellationToken)
    {
        await new RefreshManagedEventInstanceStatusCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var context = await access.GetInstanceContextAsync(
            request.ManagedEventInstanceId,
            cancellationToken);
        if (!context.IsSuccess)
        {
            return CommandResult<ManagedEventInstanceStatusView>.Failed(context.Error!);
        }

        var instance = context.Value!.Instance;
        if (instance.RegistrationState != InstanceRegistrationState.Registered
            || instance.TrustState != InstanceTrustState.Trusted
            || instance.ManagementEndpoint is null
            || instance.EventInstanceId is null)
        {
            return Failed(
                "managed_event_instance_not_registered",
                ApplicationErrorCategory.Conflict,
                "The managed Event instance must be registered and trusted before status refresh.");
        }

        var now = clock.UtcNow;
        var credential = await machineCredentials.GetActiveByDirectionAsync(
            instance.Id,
            MachineCredentialDirection.ControlPlaneToEvent,
            now,
            cancellationToken);
        if (credential is null
            || !credential.Scopes.Contains(EventManagementContract.ControlPlaneReadScope, StringComparer.Ordinal))
        {
            return Failed(
                "event_management_credential_unavailable",
                ApplicationErrorCategory.Conflict,
                "An active Event management read credential is required.");
        }

        var statusResult = await eventManagementClient.GetStatusAsync(
            instance,
            new EventMachineCredential(
                credential.KeyId,
                new MachineCredentialReference(credential.CredentialReference)),
            cancellationToken);
        if (!statusResult.IsSuccess)
        {
            await unitOfWork.ExecuteInTransactionAsync(
                token => operationalIncidents.RecordOperationFailureAsync(
                    instance.Id,
                    "event_health_unavailable",
                    now,
                    token),
                cancellationToken);
            return CommandResult<ManagedEventInstanceStatusView>.Failed(statusResult.Error!);
        }

        var status = statusResult.Value!;
        if (status.ObservedAt > now)
        {
            await unitOfWork.ExecuteInTransactionAsync(
                token => operationalIncidents.RecordOperationFailureAsync(
                    instance.Id,
                    "event_management_clock_ahead",
                    now,
                    token),
                cancellationToken);
            return Failed(
                "event_management_clock_ahead",
                ApplicationErrorCategory.Dependency,
                "The Event management observation time is ahead of the Control Plane clock.");
        }

        var compatibility = status.EventInstanceId == instance.EventInstanceId
            && status.DeploymentMode == instance.EventDeploymentMode
            && string.Equals(status.ManagementApiVersion, EventManagementContract.ApiVersion, StringComparison.Ordinal)
            && string.Equals(status.RegistrationState, "Registered", StringComparison.Ordinal)
                ? InstanceCompatibilityState.Compatible
                : InstanceCompatibilityState.Unsupported;
        var snapshotId = uuidGenerator.New();
        var fresh = now - status.ObservedAt <= TimeSpan.FromMinutes(2);

        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                instance = await managedInstances.ReloadAsync(instance.Id, transactionCancellationToken)
                    ?? throw new InvalidOperationException("The managed Event instance could not be reloaded.");
                instance.RecordCompatibility(status.EventVersion, compatibility, now);
                var snapshot = InstanceSnapshot.Create(
                    snapshotId,
                    instance.Id,
                    status.HealthState,
                    compatibility,
                    status.EventVersion,
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["deploymentMode"] = status.DeploymentMode.ToString(),
                        ["managementApiVersion"] = status.ManagementApiVersion,
                        ["registrationState"] = status.RegistrationState
                    },
                    status.ObservedAt,
                    now);
                await snapshots.AddAsync(snapshot, transactionCancellationToken);
                await operationalIncidents.ReconcileEventObservationAsync(
                    instance.Id,
                    status.HealthState,
                    compatibility,
                    fresh,
                    now,
                    transactionCancellationToken);
                await auditWriter.AppendAsync(
                    AuditEntry.Create(
                        uuidGenerator.New(),
                        AuditActorKind.HumanOperator,
                        currentActor.Subject
                            ?? throw new InvalidOperationException("The operator subject is unavailable."),
                        "managed-event-instance.status-refreshed",
                        "managed-event-instance",
                        instance.Id.ToString("D"),
                        AuditOutcome.Succeeded,
                        requestContext.CorrelationId,
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["compatibilityState"] = compatibility.ToString(),
                            ["healthState"] = status.HealthState.ToString()
                        },
                        now),
                    transactionCancellationToken);
            },
            cancellationToken);

        return CommandResult<ManagedEventInstanceStatusView>.Succeeded(
            new(
                instance.Id,
                status.EventInstanceId,
                status.DeploymentMode,
                status.EventVersion,
                status.ManagementApiVersion,
                compatibility,
                status.HealthState,
                status.ObservedAt,
                now));
    }

    private static CommandResult<ManagedEventInstanceStatusView> Failed(
        string code,
        ApplicationErrorCategory category,
        string message) =>
        CommandResult<ManagedEventInstanceStatusView>.Failed(
            new ApplicationError(code, category, message));
}

internal sealed class RefreshManagedEventInstanceStatusCommandValidator
    : AbstractValidator<RefreshManagedEventInstanceStatusCommand>
{
    public RefreshManagedEventInstanceStatusCommandValidator()
    {
        RuleFor(request => request.ManagedEventInstanceId).Must(value => value.Version == 7);
    }
}
