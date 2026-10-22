// ABOUTME: Executes managed-instance Coolify lifecycle effects with durable at-most-once dispatch evidence.
// ABOUTME: Treats abandoned or dependency-ambiguous attempts as terminal instead of repeating provider effects.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Observability;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Observability;
using Event.ControlPlane.Domain.Operations;
using Event.ControlPlane.Domain.Registration;

namespace Event.ControlPlane.Application.Features.Operations;

public sealed partial class ProvisioningOperationProcessor
{
    private static readonly TimeSpan ManagedInstanceReconciliationDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MaximumManagedInstanceObservationAge = TimeSpan.FromMinutes(2);

    private async Task ProcessManagedInstanceLifecycleAsync(
        ProvisioningOperation operation,
        string leaseOwner,
        ProvisioningExecutionSettings settings,
        CancellationToken cancellationToken)
    {
        var operationId = operation.Id;
        var operationContract = ManagedInstanceLifecycleContract.For(operation.Kind);
        if (operationContract is null
            || operation.ManagedEventInstanceId is not { } instanceId
            || operation.CurrentStep != operationContract.Step
                && operation.CurrentStep != ProvisioningOperationSteps.ReconcileObservedState)
        {
            await FailManagedOperationAsync(
                operation,
                leaseOwner,
                "operation_contract_invalid",
                "managed-event-instance.lifecycle-failed",
                null,
                cancellationToken);
            return;
        }

        if (operation.CurrentStep == operationContract.Step
            && operation.Attempts.Any(attempt =>
                attempt.Step == operationContract.Step
                && attempt.Status == OperationAttemptStatus.Abandoned))
        {
            await FailManagedOperationAsync(
                operation,
                leaseOwner,
                "provider_effect_ambiguous",
                operationContract.FailedAction,
                null,
                cancellationToken,
                markDrifted: true);
            return;
        }

        if (operation.CurrentStep == ProvisioningOperationSteps.ReconcileObservedState)
        {
            await ReconcileManagedInstanceLifecycleAsync(
                operation,
                instanceId,
                leaseOwner,
                settings,
                operationContract,
                cancellationToken);
            return;
        }

        var context = await LoadManagedInstanceLifecycleContextAsync(
            instanceId,
            operationContract.Capability,
            cancellationToken);
        if (!context.IsSuccess)
        {
            await FailManagedOperationAsync(
                operation,
                leaseOwner,
                context.Error!.Code,
                operationContract.FailedAction,
                null,
                cancellationToken);
            return;
        }

        var compatibilityError = operation.Kind == ProvisioningOperationKind.Redeploy
            ? EventCompatibilityPolicy.Evaluate()
            : null;
        if (compatibilityError is not null)
        {
            await FailManagedOperationAsync(
                operation,
                leaseOwner,
                compatibilityError.Code,
                operationContract.FailedAction,
                null,
                cancellationToken);
            return;
        }

        var serviceReference = context.Value!.ServiceReference;
        var attemptId = uuidGenerator.New();
        var startedAt = clock.UtcNow;
        operation = await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var lockedOperation = await ReloadRequiredOperationAsync(
                    operationId,
                    transactionCancellationToken);
                lockedOperation.StartAttempt(
                    attemptId,
                    operationContract.Step,
                    leaseOwner,
                    startedAt);
                return lockedOperation;
            },
            cancellationToken);
        if (!await leaseManager.HeartbeatAsync(
                operation.Id,
                leaseOwner,
                clock.UtcNow,
                settings.LeaseDuration,
                cancellationToken))
        {
            return;
        }

        var credential = new ConnectorCredentialReference(
            context.Value.Connection.RequireCredentialReference());
        var dispatched = operation.Kind == ProvisioningOperationKind.Restart
            ? await coolifyClient.RestartServiceAsync(
                context.Value.Connection.Endpoint,
                serviceReference,
                credential,
                cancellationToken)
            : await coolifyClient.RedeployServiceAsync(
                context.Value.Connection.Endpoint,
                serviceReference,
                credential,
                cancellationToken);
        var completedAt = clock.UtcNow;
        if (!dispatched.IsSuccess)
        {
            await unitOfWork.ExecuteInTransactionAsync(
                async transactionCancellationToken =>
                {
                    var lockedOperation = await ReloadRequiredOperationAsync(
                        operationId,
                        transactionCancellationToken);
                    lockedOperation.CompleteAttempt(
                        attemptId,
                        leaseOwner,
                        false,
                        dispatched.Error!.Code,
                        dispatched.Error.RedactedMessage,
                        serviceReference,
                        completedAt);
                    var terminalErrorCode = dispatched.Error.Category == ApplicationErrorCategory.Dependency
                        ? "provider_effect_unconfirmed"
                        : dispatched.Error.Code;
                    if (dispatched.Error.Category == ApplicationErrorCategory.Dependency)
                    {
                        lockedOperation.MarkDrifted(leaseOwner, terminalErrorCode, completedAt);
                    }
                    else
                    {
                        lockedOperation.MarkFailed(leaseOwner, terminalErrorCode, completedAt);
                    }
                    if (operationalIncidents is not null)
                    {
                        await operationalIncidents.RecordOperationFailureAsync(
                            instanceId,
                            lockedOperation.TerminalErrorCode!,
                            completedAt,
                            transactionCancellationToken);
                    }
                    await AppendManagedOperationAuditAsync(
                        lockedOperation,
                        operationContract.FailedAction,
                        AuditOutcome.Failed,
                        serviceReference,
                        completedAt,
                        transactionCancellationToken);
                },
                cancellationToken);
            return;
        }

        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var lockedOperation = await ReloadRequiredOperationAsync(
                    operationId,
                    transactionCancellationToken);
                lockedOperation.CompleteAttempt(
                    attemptId,
                    leaseOwner,
                    true,
                    null,
                    null,
                    serviceReference,
                    completedAt);
                lockedOperation.AdvanceStep(
                    leaseOwner,
                    operationContract.Step,
                    ProvisioningOperationSteps.ReconcileObservedState,
                    completedAt);
                lockedOperation.DeferWithoutAttempt(
                    leaseOwner,
                    completedAt.Add(ManagedInstanceReconciliationDelay),
                    completedAt);
                await AppendManagedOperationAuditAsync(
                    lockedOperation,
                    operationContract.DispatchedAction,
                    AuditOutcome.Succeeded,
                    serviceReference,
                    completedAt,
                    transactionCancellationToken);
            },
            cancellationToken);
    }

    private async Task ReconcileManagedInstanceLifecycleAsync(
        ProvisioningOperation operation,
        Guid instanceId,
        string leaseOwner,
        ProvisioningExecutionSettings settings,
        ManagedInstanceLifecycleContract operationContract,
        CancellationToken cancellationToken)
    {
        var operationId = operation.Id;
        var operationKind = operation.Kind;
        var instance = await managedInstances.GetByIdAsync(instanceId, cancellationToken);
        if (instance is null
            || instance.RegistrationState != InstanceRegistrationState.Registered
            || instance.TrustState != InstanceTrustState.Trusted
            || instance.EventInstanceId is null
            || instance.EventVersion is null
            || eventManagementClient is null
            || instanceSnapshots is null
            || machineCredentials is null)
        {
            await FailManagedOperationAsync(
                operation,
                leaseOwner,
                "event_reconciliation_contract_unavailable",
                operationContract.FailedAction,
                null,
                cancellationToken,
                markDrifted: true);
            return;
        }

        var credential = await machineCredentials.GetActiveByDirectionAsync(
            instance.Id,
            MachineCredentialDirection.ControlPlaneToEvent,
            clock.UtcNow,
            cancellationToken);
        if (credential is null
            || !credential.Scopes.Contains(
                Features.ManagedInstances.EventManagementContract.ControlPlaneReadScope,
                StringComparer.Ordinal))
        {
            await FailManagedOperationAsync(
                operation,
                leaseOwner,
                "event_management_credential_unavailable",
                operationContract.FailedAction,
                null,
                cancellationToken,
                markDrifted: true);
            return;
        }

        var providerCompletedAt = operation.Attempts
            .Where(attempt => attempt.Step == operationContract.Step
                && attempt.Status == OperationAttemptStatus.Succeeded)
            .Select(attempt => attempt.CompletedAt)
            .LastOrDefault();
        if (providerCompletedAt is null)
        {
            await FailManagedOperationAsync(
                operation,
                leaseOwner,
                "provider_dispatch_evidence_missing",
                operationContract.FailedAction,
                null,
                cancellationToken,
                markDrifted: true);
            return;
        }

        if (operation.Attempts.Count >= ProvisioningOperation.MaximumAttempts)
        {
            await FailManagedOperationAsync(
                operation,
                leaseOwner,
                "event_reconciliation_attempts_exhausted",
                operationContract.FailedAction,
                null,
                cancellationToken,
                markDrifted: true);
            return;
        }

        var attemptId = uuidGenerator.New();
        var startedAt = clock.UtcNow;
        operation = await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var lockedOperation = await ReloadRequiredOperationAsync(
                    operationId,
                    transactionCancellationToken);
                lockedOperation.StartAttempt(
                    attemptId,
                    ProvisioningOperationSteps.ReconcileObservedState,
                    leaseOwner,
                    startedAt);
                return lockedOperation;
            },
            cancellationToken);
        if (!await leaseManager.HeartbeatAsync(
                operation.Id,
                leaseOwner,
                clock.UtcNow,
                settings.LeaseDuration,
                cancellationToken))
        {
            return;
        }

        var statusResult = await eventManagementClient.GetStatusAsync(
            instance,
            new EventMachineCredential(
                credential.KeyId,
                new MachineCredentialReference(credential.CredentialReference)),
            cancellationToken);
        if (!statusResult.IsSuccess)
        {
            await CompleteManagedReconciliationFailureAsync(
                operation,
                attemptId,
                leaseOwner,
                operationContract,
                statusResult.Error!.Category == ApplicationErrorCategory.Dependency
                    ? "event_health_unavailable"
                    : statusResult.Error.Code,
                statusResult.Error.RedactedMessage,
                settings,
                null,
                cancellationToken);
            return;
        }

        var status = statusResult.Value!;
        var receivedAt = clock.UtcNow;
        var compatibility = status.EventInstanceId == instance.EventInstanceId
            && status.DeploymentMode == instance.EventDeploymentMode
            && string.Equals(
                status.ManagementApiVersion,
                Features.ManagedInstances.EventManagementContract.ApiVersion,
                StringComparison.Ordinal)
            && string.Equals(status.RegistrationState, "Registered", StringComparison.Ordinal)
            && string.Equals(status.EventVersion, instance.EventVersion, StringComparison.Ordinal)
                ? InstanceCompatibilityState.Compatible
                : InstanceCompatibilityState.Unsupported;
        var failureCode = ReconciliationFailureCode(
            status,
            instance,
            providerCompletedAt.Value,
            receivedAt,
            compatibility);
        Func<InstanceSnapshot>? snapshotFactory = status.ObservedAt <= receivedAt
            ? () => InstanceSnapshot.Create(
                    uuidGenerator.New(),
                    instanceId,
                    status.HealthState,
                    compatibility,
                    status.EventVersion,
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["source"] = "managed-lifecycle-reconciliation",
                        ["operationId"] = operationId.ToString("D"),
                        ["operationKind"] = operationKind.ToString(),
                        ["freshness"] = failureCode == "event_health_stale" ? "stale" : "current"
                    },
                    status.ObservedAt,
                    receivedAt)
            : null;
        if (failureCode is not null)
        {
            await CompleteManagedReconciliationFailureAsync(
                operation,
                attemptId,
                leaseOwner,
                operationContract,
                failureCode,
                "Event did not provide a fresh healthy observation matching the managed instance contract.",
                settings,
                snapshotFactory,
                cancellationToken);
            return;
        }

        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var lockedOperation = await ReloadRequiredOperationAsync(
                    operationId,
                    transactionCancellationToken);
                var lockedInstance = await ReloadRequiredManagedInstanceAsync(
                    instanceId,
                    transactionCancellationToken);
                lockedOperation.CompleteAttempt(
                    attemptId,
                    leaseOwner,
                    true,
                    null,
                    null,
                    status.EventInstanceId.ToString("D"),
                    receivedAt);
                lockedInstance.RecordCompatibility(
                    status.EventVersion,
                    InstanceCompatibilityState.Compatible,
                    receivedAt);
                await instanceSnapshots.AddAsync(snapshotFactory!(), transactionCancellationToken);
                lockedOperation.MarkReconciledSucceeded(
                    leaseOwner,
                    lockedOperation.DesiredStateVersion,
                    receivedAt);
                ControlPlaneTelemetry.RecordReconciliation(
                    lockedOperation.Kind.ToString(),
                    "succeeded");
                if (operationalIncidents is not null)
                {
                    await operationalIncidents.ReconcileLifecycleObservationAsync(
                        lockedInstance.Id,
                        lockedOperation.Id,
                        providerCompletedAt.Value,
                        status.ObservedAt,
                        status.HealthState,
                        InstanceCompatibilityState.Compatible,
                        fresh: true,
                        receivedAt,
                        transactionCancellationToken);
                }
                await AppendManagedOperationAuditAsync(
                    lockedOperation,
                    operationContract.SucceededAction,
                    AuditOutcome.Succeeded,
                    status.EventInstanceId.ToString("D"),
                    receivedAt,
                    transactionCancellationToken);
            },
            cancellationToken);
    }

    private async Task CompleteManagedReconciliationFailureAsync(
        ProvisioningOperation operation,
        Guid attemptId,
        string leaseOwner,
        ManagedInstanceLifecycleContract operationContract,
        string errorCode,
        string redactedError,
        ProvisioningExecutionSettings settings,
        Func<InstanceSnapshot>? snapshotFactory,
        CancellationToken cancellationToken)
    {
        var failedAt = clock.UtcNow;
        var operationId = operation.Id;
        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var lockedOperation = await ReloadRequiredOperationAsync(
                    operationId,
                    transactionCancellationToken);
                lockedOperation.CompleteAttempt(
                    attemptId,
                    leaseOwner,
                    false,
                    errorCode,
                    redactedError,
                    null,
                    failedAt);
                if (snapshotFactory is not null)
                {
                    await instanceSnapshots!.AddAsync(
                        snapshotFactory(),
                        transactionCancellationToken);
                }

                if (lockedOperation.Attempts.Count < ProvisioningOperation.MaximumAttempts
                    && errorCode is (
                        "event_health_unavailable"
                        or "event_health_stale"
                        or "event_health_degraded"))
                {
                    lockedOperation.ScheduleRetry(
                        leaseOwner,
                        failedAt.Add(ManagedReconciliationRetryDelay(lockedOperation, settings)),
                        failedAt);
                }
                else
                {
                    lockedOperation.MarkDrifted(leaseOwner, errorCode, failedAt);
                }

                if (operationalIncidents is not null)
                {
                    await operationalIncidents.RecordOperationFailureAsync(
                        lockedOperation.ManagedEventInstanceId!.Value,
                        errorCode,
                        failedAt,
                        transactionCancellationToken);
                }

                ControlPlaneTelemetry.RecordReconciliation(
                    lockedOperation.Kind.ToString(),
                    errorCode);

                await AppendManagedOperationAuditAsync(
                    lockedOperation,
                    operationContract.FailedAction,
                    AuditOutcome.Failed,
                    errorCode,
                    failedAt,
                    transactionCancellationToken);
            },
            cancellationToken);
    }

    private static TimeSpan ManagedReconciliationRetryDelay(
        ProvisioningOperation operation,
        ProvisioningExecutionSettings settings)
    {
        var exponent = Math.Min(operation.Attempts.Count - 1, 10);
        var ticks = Math.Min(
            settings.InitialRetryDelay.Ticks * (1L << exponent),
            settings.MaximumRetryDelay.Ticks);
        return TimeSpan.FromTicks(ticks);
    }

    private static string? ReconciliationFailureCode(
        EventInstanceStatus status,
        ManagedEventInstance instance,
        DateTimeOffset providerCompletedAt,
        DateTimeOffset receivedAt,
        InstanceCompatibilityState compatibility)
    {
        if (status.ObservedAt > receivedAt)
        {
            return "event_management_clock_ahead";
        }

        if (status.ObservedAt <= providerCompletedAt
            || receivedAt - status.ObservedAt > MaximumManagedInstanceObservationAge)
        {
            return "event_health_stale";
        }

        if (status.EventInstanceId != instance.EventInstanceId
            || status.DeploymentMode != instance.EventDeploymentMode
            || !string.Equals(status.RegistrationState, "Registered", StringComparison.Ordinal))
        {
            return "event_identity_drift";
        }

        if (compatibility != InstanceCompatibilityState.Compatible)
        {
            return "event_compatibility_drift";
        }

        return status.HealthState == InstanceHealthState.Healthy
            ? null
            : "event_health_degraded";
    }

    private async Task<CommandResult<ManagedInstanceLifecycleContext>>
        LoadManagedInstanceLifecycleContextAsync(
            Guid instanceId,
            string requiredCapability,
            CancellationToken cancellationToken)
    {
        var instance = await managedInstances.GetByIdAsync(instanceId, cancellationToken);
        if (instance is null
            || instance.RegistrationState != InstanceRegistrationState.Registered
            || instance.TrustState != InstanceTrustState.Trusted)
        {
            return ManagedContextFailed(
                "managed_event_instance_not_ready",
                "The managed Event instance is not registered and trusted.");
        }

        var bindings = await managedInstanceBindings.ListByInstanceAsync(instanceId, cancellationToken);
        var services = bindings
            .Where(binding => binding.Kind == ManagedInstanceProviderResourceKind.Service)
            .ToArray();
        if (services.Length != 1
            || bindings.Any(binding =>
                binding.InfrastructureConnectionId != services[0].InfrastructureConnectionId))
        {
            return ManagedContextFailed(
                "managed_instance_service_binding_invalid",
                "The managed Event instance does not have one coherent Coolify service binding.");
        }

        var connection = await connections.GetByIdAsync(
            services[0].InfrastructureConnectionId,
            cancellationToken);
        if (connection is null
            || !CoolifyConnectionCapabilityPolicy.Supports(
                connection,
                requiredCapability))
        {
            return ManagedContextFailed(
                "coolify_capability_unavailable",
                "The validated Coolify capability snapshot does not permit this service operation.");
        }

        return CommandResult<ManagedInstanceLifecycleContext>.Succeeded(
            new(connection, services[0].ExternalReference));
    }

    private async Task FailManagedOperationAsync(
        ProvisioningOperation operation,
        string leaseOwner,
        string errorCode,
        string failedAction,
        string? serviceReference,
        CancellationToken cancellationToken,
        bool markDrifted = false)
    {
        var failedAt = clock.UtcNow;
        var operationId = operation.Id;
        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var lockedOperation = await ReloadRequiredOperationAsync(
                    operationId,
                    transactionCancellationToken);
                if (markDrifted)
                {
                    lockedOperation.MarkDrifted(leaseOwner, errorCode, failedAt);
                }
                else
                {
                    lockedOperation.MarkFailed(leaseOwner, errorCode, failedAt);
                }
                if (operationalIncidents is not null
                    && lockedOperation.ManagedEventInstanceId is { } instanceId)
                {
                    await operationalIncidents.RecordOperationFailureAsync(
                        instanceId,
                        errorCode,
                        failedAt,
                        transactionCancellationToken);
                }
                await AppendManagedOperationAuditAsync(
                    lockedOperation,
                    failedAction,
                    AuditOutcome.Failed,
                    serviceReference,
                    failedAt,
                    transactionCancellationToken);
            },
            cancellationToken);
    }

    private Task AppendManagedOperationAuditAsync(
        ProvisioningOperation operation,
        string action,
        AuditOutcome outcome,
        string? serviceReference,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["managedEventInstanceId"] = operation.ManagedEventInstanceId!.Value.ToString("D"),
            ["currentStep"] = operation.CurrentStep,
            ["status"] = operation.Status.ToString()
        };
        if (serviceReference is not null)
        {
            metadata["serviceReference"] = serviceReference;
        }

        return auditWriter.AppendAsync(
            AuditEntry.Create(
                uuidGenerator.New(),
                AuditActorKind.Service,
                "provisioning-runner",
                action,
                "provisioning-operation",
                operation.Id.ToString("D"),
                outcome,
                operation.CorrelationId ?? operation.Id.ToString("D"),
                metadata,
                occurredAt),
            cancellationToken);
    }

    private static CommandResult<ManagedInstanceLifecycleContext> ManagedContextFailed(
        string code,
        string message) =>
        CommandResult<ManagedInstanceLifecycleContext>.Failed(
            new ApplicationError(code, ApplicationErrorCategory.Conflict, message));

    private sealed record ManagedInstanceLifecycleContext(
        InfrastructureConnection Connection,
        string ServiceReference);

    private sealed record ManagedInstanceLifecycleContract(
        string Step,
        string Capability,
        string DispatchedAction,
        string SucceededAction,
        string FailedAction)
    {
        public static ManagedInstanceLifecycleContract? For(ProvisioningOperationKind kind) =>
            kind switch
            {
                ProvisioningOperationKind.Restart => new(
                    ProvisioningOperationSteps.RestartEventStack,
                    CoolifyCapabilityNames.ServicesRestart,
                    "managed-event-instance.restart-dispatched",
                    "managed-event-instance.restarted",
                    "managed-event-instance.restart-failed"),
                ProvisioningOperationKind.Redeploy => new(
                    ProvisioningOperationSteps.RedeployEventStack,
                    CoolifyCapabilityNames.ServicesRedeploy,
                    "managed-event-instance.redeploy-dispatched",
                    "managed-event-instance.redeployed",
                    "managed-event-instance.redeploy-failed"),
                _ => null
            };
    }
}
