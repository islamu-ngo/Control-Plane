// ABOUTME: Schedules partner-authorized managed-instance lifecycle operations through the durable pipeline.
// ABOUTME: Binds each idempotent intent to one verified Coolify service without invoking the provider inline.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Features.Partners;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Operations;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.Operations;

public sealed record RestartManagedEventInstanceCommand(
    Guid ManagedEventInstanceId,
    string IdempotencyKey)
    : IRequest<CommandResult<ProvisioningOperationView>>, IAuthorizedRequest;

public sealed record RedeployManagedEventInstanceCommand(
    Guid ManagedEventInstanceId,
    string IdempotencyKey)
    : IRequest<CommandResult<ProvisioningOperationView>>, IAuthorizedRequest;

public sealed class ManagedEventInstanceOperationCommandHandler(
    ActivePartnerManagedInstanceAccess access,
    IPartnerAccountRepository partnerAccounts,
    ICustomerAccountRepository customerAccounts,
    IManagedEventInstanceRepository managedInstances,
    IInfrastructureConnectionRepository connections,
    IManagedInstanceProviderResourceBindingRepository bindings,
    IProvisioningOperationRepository operations,
    ControlPlaneCapacityPolicyService capacity,
    IdempotencyService idempotency,
    IUnitOfWork unitOfWork,
    IAuditWriter auditWriter,
    ICurrentActor currentActor,
    IRequestContext requestContext,
    IUuidGenerator uuidGenerator,
    IClock clock,
    ManagedInstanceLifecycleSafetyEvaluator lifecycleSafety)
    : IRequestHandler<RestartManagedEventInstanceCommand, CommandResult<ProvisioningOperationView>>,
      IRequestHandler<RedeployManagedEventInstanceCommand, CommandResult<ProvisioningOperationView>>
{
    private static readonly TimeSpan IdempotencyRetention = TimeSpan.FromHours(24);
    private const string ActiveOperationErrorCode = "managed_instance_operation_in_progress";

    public async Task<CommandResult<ProvisioningOperationView>> Handle(
        RestartManagedEventInstanceCommand request,
        CancellationToken cancellationToken)
    {
        await new RestartManagedEventInstanceCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        return await ScheduleAsync(
            request.ManagedEventInstanceId,
            request.IdempotencyKey,
            ManagedInstanceOperationContract.Restart,
            cancellationToken);
    }

    public async Task<CommandResult<ProvisioningOperationView>> Handle(
        RedeployManagedEventInstanceCommand request,
        CancellationToken cancellationToken)
    {
        await new RedeployManagedEventInstanceCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        return await ScheduleAsync(
            request.ManagedEventInstanceId,
            request.IdempotencyKey,
            ManagedInstanceOperationContract.Redeploy,
            cancellationToken);
    }

    private async Task<CommandResult<ProvisioningOperationView>> ScheduleAsync(
        Guid managedEventInstanceId,
        string idempotencyKey,
        ManagedInstanceOperationContract operationContract,
        CancellationToken cancellationToken)
    {
        var context = await access.GetInstanceContextAsync(
            managedEventInstanceId,
            cancellationToken);
        if (!context.IsSuccess)
        {
            return Failed(context.Error!);
        }

        var instance = context.Value!.Instance;
        if (context.Value.Customer.Status != Event.ControlPlane.Domain.Accounts.AccountStatus.Active)
        {
            return Failed(Conflict(
                "customer_archived",
                "An archived customer cannot schedule managed-instance operations."));
        }

        if (instance.RegistrationState != InstanceRegistrationState.Registered
            || instance.TrustState != InstanceTrustState.Trusted)
        {
            return Failed(Conflict(
                "managed_event_instance_not_ready",
                "The managed Event instance must be registered and trusted before lifecycle operations."));
        }

        var currentBindings = await bindings.ListByInstanceAsync(
            managedEventInstanceId,
            cancellationToken);
        var serviceBindings = currentBindings
            .Where(binding => binding.Kind == ManagedInstanceProviderResourceKind.Service)
            .ToArray();
        if (serviceBindings.Length != 1
            || currentBindings.Any(binding =>
                binding.InfrastructureConnectionId != serviceBindings[0].InfrastructureConnectionId)
            || !serviceBindings[0].CanMutate)
        {
            return Failed(Conflict(
                "managed_instance_service_binding_invalid",
                "The managed Event instance must have one coherent Control Plane-owned Coolify service binding."));
        }

        var connection = await access.GetConnectionWithCapabilityAsync(
            serviceBindings[0].InfrastructureConnectionId,
            context.Value.Partner.Id,
            operationContract.Capability,
            cancellationToken);
        if (!connection.IsSuccess)
        {
            return Failed(connection.Error!);
        }

        var requestHash = HashRequest(
            managedEventInstanceId,
            serviceBindings[0],
            operationContract.Kind);
        var partnerAccountId = context.Value.Partner.Id;
        var customerAccountId = context.Value.Customer.Id;
        return await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var decision = await idempotency.BeginAsync(
                    operationContract.IdempotencyRoute,
                    currentActor.Subject!,
                    idempotencyKey,
                    requestHash,
                    IdempotencyRetention,
                    transactionCancellationToken);
                var replay = await ResolveExistingAsync(decision, transactionCancellationToken);
                if (replay is not null)
                {
                    return replay;
                }

                await capacity.AcquireLockAsync(partnerAccountId, transactionCancellationToken);
                var partner = await partnerAccounts.ReloadAsync(
                    partnerAccountId,
                    transactionCancellationToken);
                var customer = await customerAccounts.ReloadAsync(
                    customerAccountId,
                    transactionCancellationToken);
                var lockedInstance = await managedInstances.ReloadAsync(
                    managedEventInstanceId,
                    transactionCancellationToken);
                var lockedBindings = await bindings.ListByInstanceAsync(
                    managedEventInstanceId,
                    transactionCancellationToken);
                var lockedServiceBindings = lockedBindings
                    .Where(binding => binding.Kind == ManagedInstanceProviderResourceKind.Service)
                    .ToArray();
                var lockedConnection = lockedServiceBindings.Length == 1
                    ? await connections.ReloadAsync(
                        lockedServiceBindings[0].InfrastructureConnectionId,
                        transactionCancellationToken)
                    : null;
                var stateChanged = partner is null
                    || partner.Status != Event.ControlPlane.Domain.Accounts.AccountStatus.Active
                    || customer is null
                    || customer.PartnerAccountId != partner.Id
                    || customer.Status != Event.ControlPlane.Domain.Accounts.AccountStatus.Active
                    || lockedInstance is null
                    || lockedInstance.CustomerAccountId != customer.Id
                    || lockedInstance.RegistrationState != InstanceRegistrationState.Registered
                    || lockedInstance.TrustState != InstanceTrustState.Trusted
                    || lockedServiceBindings.Length != 1
                    || lockedBindings.Any(binding =>
                        binding.InfrastructureConnectionId
                            != lockedServiceBindings[0].InfrastructureConnectionId)
                    || !lockedServiceBindings[0].CanMutate
                    || lockedConnection is null
                    || lockedConnection.PartnerAccountId != partner.Id
                    || !CoolifyConnectionCapabilityPolicy.Supports(
                        lockedConnection,
                        operationContract.Capability);
                if (stateChanged)
                {
                    const string code = "managed_instance_operation_state_changed";
                    await FailIdempotencyAsync(
                        decision.RecordId,
                        code,
                        transactionCancellationToken);
                    return Failed(Conflict(
                        code,
                        "The customer, instance, provider binding, or connection changed; reload before retrying."));
                }

                var compatibilityError = operationContract.Kind == ProvisioningOperationKind.Redeploy
                    ? EventCompatibilityPolicy.Evaluate()
                    : null;
                if (compatibilityError is not null)
                {
                    await FailIdempotencyAsync(
                        decision.RecordId,
                        compatibilityError.Code,
                        transactionCancellationToken);
                    return Failed(compatibilityError);
                }

                var capacityError = await capacity.CheckOperationCapacityAsync(
                    partner!,
                    lockedInstance!.DeploymentId,
                    transactionCancellationToken);
                if (capacityError is not null)
                {
                    await FailIdempotencyAsync(
                        decision.RecordId,
                        capacityError.Code,
                        transactionCancellationToken);
                    return Failed(capacityError);
                }

                var lifecycleGate = await lifecycleSafety.EvaluateAsync(
                    partner!.Id,
                    managedEventInstanceId,
                    transactionCancellationToken);
                if (lifecycleGate.IsBlocked)
                {
                    await FailIdempotencyAsync(
                        decision.RecordId,
                        ManagedInstanceLifecycleOperationPolicy.ReconciliationRequiredErrorCode,
                        transactionCancellationToken);
                    return Failed(Conflict(
                        ManagedInstanceLifecycleOperationPolicy.ReconciliationRequiredErrorCode,
                        "Lifecycle reconciliation must be completed before another provider effect can be scheduled."));
                }

                var active = await operations.GetActiveByManagedInstanceAsync(
                    managedEventInstanceId,
                    transactionCancellationToken);
                if (active is not null)
                {
                    if (active.Kind != operationContract.Kind)
                    {
                        await FailIdempotencyAsync(
                            decision.RecordId,
                            ActiveOperationErrorCode,
                            transactionCancellationToken);
                        return Failed(Conflict(
                            ActiveOperationErrorCode,
                            "Another managed-instance lifecycle operation is already active."));
                    }

                    await CompleteIdempotencyAsync(
                        decision.RecordId,
                        active.Id,
                        transactionCancellationToken);
                    return Succeeded(active);
                }

                var now = clock.UtcNow;
                var operation = operationContract.CreateOperation(
                    uuidGenerator.New(),
                    managedEventInstanceId,
                    decision.RecordId,
                    requestContext.CorrelationId,
                    now);
                await operations.AddAsync(operation, transactionCancellationToken);
                await auditWriter.AppendAsync(
                    CreateAudit(
                        operation,
                        lockedServiceBindings[0],
                        operationContract.ScheduledAction,
                        now),
                    transactionCancellationToken);
                await CompleteIdempotencyAsync(
                    decision.RecordId,
                    operation.Id,
                    transactionCancellationToken);
                return Succeeded(operation);
            },
            cancellationToken);
    }

    private async Task<CommandResult<ProvisioningOperationView>?> ResolveExistingAsync(
        IdempotencyDecisionResult decision,
        CancellationToken cancellationToken)
    {
        if (decision.Decision == IdempotencyDecision.Acquired)
        {
            return null;
        }

        if (decision.Decision is IdempotencyDecision.Replay or IdempotencyDecision.InProgress)
        {
            if (decision.Decision == IdempotencyDecision.Replay)
            {
                var stored = ReadStoredResult(decision.Result);
                if (stored?.ErrorCode is { } errorCode)
                {
                    return Failed(Conflict(
                        errorCode,
                        errorCode == ManagedInstanceLifecycleOperationPolicy.ReconciliationRequiredErrorCode
                            ? "Lifecycle reconciliation must be completed before another provider effect can be scheduled."
                            : "Another managed-instance lifecycle operation is already active."));
                }

                var storedOperation = stored?.OperationId is { } operationId
                    ? await operations.GetByIdAsync(operationId, cancellationToken)
                    : null;
                return storedOperation is null
                    ? Failed(Conflict(
                        "idempotency_request_in_progress",
                        "An identical lifecycle request is still being committed."))
                    : Succeeded(storedOperation);
            }

            var pendingOperation = await operations.GetByIdempotencyRecordIdAsync(
                decision.RecordId,
                cancellationToken);
            return pendingOperation is null
                ? Failed(Conflict(
                    "idempotency_request_in_progress",
                    "An identical lifecycle request is still being committed."))
                : Succeeded(pendingOperation);
        }

        return decision.Decision == IdempotencyDecision.Conflict
            ? Failed(Conflict(
                "idempotency_key_conflict",
                "The Idempotency-Key was already used for a different request."))
            : Failed(Conflict(
                "idempotency_key_expired",
                "The Idempotency-Key reservation has expired and cannot be reused."));
    }

    private static StoredOperationResult? ReadStoredResult(string? result)
    {
        try
        {
            return JsonSerializer.Deserialize<StoredOperationResult>(result ?? string.Empty);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task CompleteIdempotencyAsync(
        Guid recordId,
        Guid operationId,
        CancellationToken cancellationToken)
    {
        var stored = JsonSerializer.Serialize(new StoredOperationResult(operationId, null));
        if (!await idempotency.CompleteAsync(recordId, 202, stored, cancellationToken))
        {
            throw new InvalidOperationException("The lifecycle idempotency response could not be recorded.");
        }
    }

    private async Task FailIdempotencyAsync(
        Guid recordId,
        string errorCode,
        CancellationToken cancellationToken)
    {
        var stored = JsonSerializer.Serialize(new StoredOperationResult(null, errorCode));
        if (!await idempotency.FailAsync(recordId, 409, stored, cancellationToken))
        {
            throw new InvalidOperationException("The lifecycle idempotency conflict could not be recorded.");
        }
    }

    private AuditEntry CreateAudit(
        ProvisioningOperation operation,
        ManagedInstanceProviderResourceBinding serviceBinding,
        string action,
        DateTimeOffset occurredAt) =>
        AuditEntry.Create(
            uuidGenerator.New(),
            AuditActorKind.HumanOperator,
            currentActor.Subject!,
            action,
            "provisioning-operation",
            operation.Id.ToString("D"),
            AuditOutcome.Succeeded,
            requestContext.CorrelationId,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["managedEventInstanceId"] = operation.ManagedEventInstanceId!.Value.ToString("D"),
                ["infrastructureConnectionId"] =
                    serviceBinding.InfrastructureConnectionId.ToString("D"),
                ["serviceReference"] = serviceBinding.ExternalReference,
                ["initialStep"] = operation.CurrentStep
            },
            occurredAt);

    private static byte[] HashRequest(
        Guid managedEventInstanceId,
        ManagedInstanceProviderResourceBinding serviceBinding,
        ProvisioningOperationKind kind) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(
            '\n',
            managedEventInstanceId.ToString("D"),
            serviceBinding.InfrastructureConnectionId.ToString("D"),
            serviceBinding.ExternalReference,
            kind.ToString())));

    private sealed record StoredOperationResult(Guid? OperationId, string? ErrorCode);

    private sealed record ManagedInstanceOperationContract(
        ProvisioningOperationKind Kind,
        string Capability,
        string IdempotencyRoute,
        string ScheduledAction)
    {
        public static ManagedInstanceOperationContract Restart { get; } = new(
            ProvisioningOperationKind.Restart,
            CoolifyCapabilityNames.ServicesRestart,
            "managed-event-instance.restart",
            "managed-event-instance.restart-scheduled");

        public static ManagedInstanceOperationContract Redeploy { get; } = new(
            ProvisioningOperationKind.Redeploy,
            CoolifyCapabilityNames.ServicesRedeploy,
            "managed-event-instance.redeploy",
            "managed-event-instance.redeploy-scheduled");

        public ProvisioningOperation CreateOperation(
            Guid id,
            Guid managedEventInstanceId,
            Guid idempotencyRecordId,
            string correlationId,
            DateTimeOffset createdAt) =>
            Kind == ProvisioningOperationKind.Restart
                ? ProvisioningOperation.CreateManagedInstanceRestart(
                    id,
                    managedEventInstanceId,
                    idempotencyRecordId,
                    correlationId,
                    createdAt)
                : ProvisioningOperation.CreateManagedInstanceRedeploy(
                    id,
                    managedEventInstanceId,
                    idempotencyRecordId,
                    correlationId,
                    createdAt);
    }

    private static ApplicationError Conflict(string code, string message) =>
        new(code, ApplicationErrorCategory.Conflict, message);

    private static CommandResult<ProvisioningOperationView> Failed(ApplicationError error) =>
        CommandResult<ProvisioningOperationView>.Failed(error);

    private static CommandResult<ProvisioningOperationView> Succeeded(
        ProvisioningOperation operation) =>
        CommandResult<ProvisioningOperationView>.Succeeded(ProvisioningOperationView.From(operation));
}

internal sealed class RestartManagedEventInstanceCommandValidator
    : AbstractValidator<RestartManagedEventInstanceCommand>
{
    public RestartManagedEventInstanceCommandValidator()
    {
        RuleFor(request => request.ManagedEventInstanceId).NotEmpty();
        RuleFor(request => request.IdempotencyKey)
            .NotEmpty()
            .MaximumLength(200)
            .Must(value => value.All(character => character is >= '!' and <= '~'));
    }
}

internal sealed class RedeployManagedEventInstanceCommandValidator
    : AbstractValidator<RedeployManagedEventInstanceCommand>
{
    public RedeployManagedEventInstanceCommandValidator()
    {
        RuleFor(request => request.ManagedEventInstanceId).NotEmpty();
        RuleFor(request => request.IdempotencyKey)
            .NotEmpty()
            .MaximumLength(200)
            .Must(value => value.All(character => character is >= '!' and <= '~'));
    }
}
