// ABOUTME: Schedules exact approved deployment revisions and exposes partner-owned operation state.
// ABOUTME: Commits operation, initial typed step, audit, and idempotent replay evidence before provider effects.

using System.Globalization;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Features.Partners;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Operations;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.Operations;

public sealed record ProvisionApprovedRevisionCommand(
    Guid DeploymentId,
    long Revision,
    string SpecificationHash,
    string PreviewHash,
    string IdempotencyKey)
    : IRequest<CommandResult<ProvisioningOperationView>>, IAuthorizedRequest;

public sealed record GetProvisioningOperationQuery(Guid OperationId)
    : IRequest<CommandResult<ProvisioningOperationView>>, IAuthorizedRequest;

public sealed record RequestProvisioningOperationCancellationCommand(Guid OperationId)
    : IRequest<CommandResult<ProvisioningOperationView>>, IAuthorizedRequest;

public sealed record OperationAttemptView(
    Guid Id,
    int Number,
    string Step,
    OperationAttemptStatus Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    string? ErrorCode,
    string? ExternalCorrelationReference);

public sealed record ProvisioningOperationView(
    Guid Id,
    Guid? DeploymentId,
    Guid? ManagedEventInstanceId,
    Guid? ClientOnboardingOrderId,
    ProvisioningOperationKind Kind,
    ProvisioningOperationStatus Status,
    long DesiredStateVersion,
    long? ApprovedRevision,
    string? SpecificationHash,
    string? DesiredStateHash,
    string? ObservedStateHash,
    string CurrentStep,
    OperationReconciliationStatus ReconciliationStatus,
    DateTimeOffset? NextAttemptAt,
    DateTimeOffset? CancellationRequestedAt,
    string? TerminalErrorCode,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<OperationAttemptView> Attempts)
{
    internal static ProvisioningOperationView From(ProvisioningOperation operation) =>
        new(
            operation.Id,
            operation.DeploymentId,
            operation.ManagedEventInstanceId,
            operation.ClientOnboardingOrderId,
            operation.Kind,
            operation.Status,
            operation.DesiredStateVersion,
            operation.ApprovedRevision,
            operation.SpecificationHash,
            operation.DesiredStateHash,
            operation.ObservedStateHash,
            operation.CurrentStep,
            operation.ReconciliationStatus,
            operation.NextAttemptAt,
            operation.CancellationRequestedAt,
            operation.TerminalErrorCode,
            operation.CreatedAt,
            operation.UpdatedAt,
            operation.CompletedAt,
            operation.Attempts.Select(attempt => new OperationAttemptView(
                attempt.Id,
                attempt.Number,
                attempt.Step,
                attempt.Status,
                attempt.StartedAt,
                attempt.CompletedAt,
                attempt.ErrorCode,
                attempt.ExternalCorrelationReference)).ToArray());
}

public sealed class ProvisionApprovedRevisionCommandHandler(
    ActivePartnerDeploymentAccess access,
    IPartnerAccountRepository partnerAccounts,
    ICustomerAccountRepository customerAccounts,
    IEventDeploymentRepository deployments,
    IInfrastructureConnectionRepository connections,
    IEventDeploymentRevisionRepository revisions,
    IProvisioningOperationRepository operations,
    ControlPlaneCapacityPolicyService capacity,
    DeploymentSpecificationCanonicalizer canonicalizer,
    IdempotencyService idempotency,
    IUnitOfWork unitOfWork,
    IAuditWriter auditWriter,
    ICurrentActor currentActor,
    IRequestContext requestContext,
    IUuidGenerator uuidGenerator,
    IClock clock)
    : IRequestHandler<ProvisionApprovedRevisionCommand, CommandResult<ProvisioningOperationView>>
{
    private static readonly TimeSpan IdempotencyRetention = TimeSpan.FromHours(24);
    private const string IdempotencyRoute = "event-deployment.provision";

    public async Task<CommandResult<ProvisioningOperationView>> Handle(
        ProvisionApprovedRevisionCommand request,
        CancellationToken cancellationToken)
    {
        await new ProvisionApprovedRevisionCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var context = await access.GetDeploymentContextAsync(request.DeploymentId, cancellationToken);
        if (!context.IsSuccess)
        {
            return Failed(context.Error!);
        }

        if (context.Value!.Deployment.Status == EventDeploymentStatus.Archived)
        {
            return Failed(Conflict("deployment_archived", "An archived deployment cannot be provisioned."));
        }

        if (context.Value.Customer.Status != Event.ControlPlane.Domain.Accounts.AccountStatus.Active)
        {
            return Failed(Conflict(
                "customer_archived",
                "An archived customer cannot schedule deployment operations."));
        }

        var capabilityError = ActivePartnerDeploymentAccess.EnsureProvisionable(
            context.Value.Connection,
            context.Value.Deployment.DesiredState);
        if (capabilityError is not null)
        {
            return Failed(capabilityError);
        }

        var revision = await revisions.GetAsync(request.DeploymentId, request.Revision, cancellationToken);
        var latest = await revisions.GetLatestAsync(request.DeploymentId, cancellationToken);
        if (revision is null || latest?.Id != revision.Id)
        {
            return Failed(Conflict(
                "deployment_revision_not_current",
                "Only the current deployment preview revision can be provisioned."));
        }

        var (_, currentSpecificationHash) = canonicalizer.CanonicalizeSpecification(
            context.Value.Deployment.DesiredState);
        if (revision.Status != EventDeploymentRevisionStatus.Approved
            || revision.HasBlockedSteps
            || !string.Equals(revision.SpecificationHash, request.SpecificationHash, StringComparison.Ordinal)
            || !string.Equals(revision.PreviewHash, request.PreviewHash, StringComparison.Ordinal)
            || !string.Equals(currentSpecificationHash, request.SpecificationHash, StringComparison.Ordinal))
        {
            return Failed(Conflict(
                "deployment_revision_not_approved",
                "Provisioning requires the current exact approved deployment preview revision."));
        }

        var requestHash = HashRequest(request);
        return await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var decision = await idempotency.BeginAsync(
                    IdempotencyRoute,
                    currentActor.Subject!,
                    request.IdempotencyKey,
                    requestHash,
                    IdempotencyRetention,
                    transactionCancellationToken);
                var existingResult = await ResolveExistingAsync(
                    decision,
                    transactionCancellationToken);
                if (existingResult is not null)
                {
                    return existingResult;
                }

                await capacity.AcquireLockAsync(context.Value.Partner, transactionCancellationToken);
                var partner = await partnerAccounts.ReloadAsync(
                    context.Value.Partner.Id,
                    transactionCancellationToken);
                var customer = await customerAccounts.ReloadAsync(
                    context.Value.Customer.Id,
                    transactionCancellationToken);
                var deployment = await deployments.ReloadAsync(
                    request.DeploymentId,
                    transactionCancellationToken);
                var revision = await revisions.ReloadAsync(
                    request.DeploymentId,
                    request.Revision,
                    transactionCancellationToken);
                var connection = deployment is null
                    ? null
                    : await connections.ReloadAsync(
                        deployment.InfrastructureConnectionId,
                        transactionCancellationToken);
                var latest = await revisions.GetLatestAsync(
                    request.DeploymentId,
                    transactionCancellationToken);
                var stateError = partner is null
                    || partner.Status != Event.ControlPlane.Domain.Accounts.AccountStatus.Active
                    || customer is null
                    || customer.PartnerAccountId != partner.Id
                    || customer.Status != Event.ControlPlane.Domain.Accounts.AccountStatus.Active
                    || deployment is null
                    || deployment.CustomerAccountId != customer.Id
                    || deployment.Status == EventDeploymentStatus.Archived
                    || connection is null
                    || ActivePartnerDeploymentAccess.EnsureProvisionable(
                        connection,
                        deployment.DesiredState) is not null
                    || revision is null
                    || latest?.Id != revision.Id
                    || revision.Status != EventDeploymentRevisionStatus.Approved
                    || revision.HasBlockedSteps
                    || !string.Equals(
                        revision.SpecificationHash,
                        request.SpecificationHash,
                        StringComparison.Ordinal)
                    || !string.Equals(
                        revision.PreviewHash,
                        request.PreviewHash,
                        StringComparison.Ordinal)
                    || !string.Equals(
                        canonicalizer.CanonicalizeSpecification(deployment.DesiredState).Hash,
                        request.SpecificationHash,
                        StringComparison.Ordinal)
                    ? Conflict(
                        "deployment_provisioning_state_changed",
                        "The customer, deployment, connection, or approved revision changed; reload before retrying.")
                    : null;
                if (stateError is not null)
                {
                    await FailIdempotencyAsync(
                        decision.RecordId,
                        stateError.Code,
                        transactionCancellationToken);
                    return Failed(stateError);
                }

                var capacityError = await capacity.CheckOperationCapacityAsync(
                    partner!,
                    request.DeploymentId,
                    transactionCancellationToken);
                capacityError ??= await capacity.CheckManagedInstanceCapacityAsync(
                    partner!,
                    customer!.Id,
                    transactionCancellationToken);
                if (capacityError is not null)
                {
                    await FailIdempotencyAsync(
                        decision.RecordId,
                        capacityError.Code,
                        transactionCancellationToken);
                    return Failed(capacityError);
                }

                var existingRevisionOperation = await operations.GetByDeploymentRevisionAsync(
                    request.DeploymentId,
                    request.Revision,
                    transactionCancellationToken);
                if (existingRevisionOperation is not null)
                {
                    await CompleteIdempotencyAsync(
                        decision.RecordId,
                        existingRevisionOperation.Id,
                        transactionCancellationToken);
                    return Succeeded(existingRevisionOperation);
                }

                var now = clock.UtcNow;
                var operation = ProvisioningOperation.CreateProvision(
                    uuidGenerator.New(),
                    request.DeploymentId,
                    deployment!.DesiredStateVersion,
                    request.Revision,
                    request.SpecificationHash,
                    request.PreviewHash,
                    decision.RecordId,
                    requestContext.CorrelationId,
                    now);
                await operations.AddAsync(operation, transactionCancellationToken);
                await auditWriter.AppendAsync(
                    CreateAudit(operation, currentActor.Subject!, requestContext.CorrelationId, now),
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

        if (decision.Decision == IdempotencyDecision.Replay)
        {
            var stored = ReadStoredOperation(decision.Result);
            if (stored?.ErrorCode is { } errorCode)
            {
                return Failed(Conflict(errorCode, "The idempotent provisioning request was rejected."));
            }

            var operation = stored?.OperationId is { } operationId
                ? await operations.GetByIdAsync(operationId, cancellationToken)
                : null;
            return operation is null
                ? Failed(Conflict(
                    "idempotency_request_in_progress",
                    "An identical provisioning request is still being committed."))
                : Succeeded(operation);
        }

        if (decision.Decision == IdempotencyDecision.InProgress)
        {
            var operation = await operations.GetByIdempotencyRecordIdAsync(
                decision.RecordId,
                cancellationToken);
            return operation is null
                ? Failed(Conflict(
                    "idempotency_request_in_progress",
                    "An identical provisioning request is still being committed."))
                : Succeeded(operation);
        }

        return decision.Decision == IdempotencyDecision.Conflict
            ? Failed(Conflict(
                "idempotency_key_conflict",
                "The Idempotency-Key was already used for a different request."))
            : Failed(Conflict(
                "idempotency_key_expired",
                "The Idempotency-Key reservation has expired and cannot be reused."));
    }

    private static StoredProvisioningOperationResult? ReadStoredOperation(string? result)
    {
        try
        {
            return JsonSerializer.Deserialize<StoredProvisioningOperationResult>(result ?? string.Empty);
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
        var stored = JsonSerializer.Serialize(new StoredProvisioningOperationResult(operationId, null));
        if (!await idempotency.CompleteAsync(recordId, 202, stored, cancellationToken))
        {
            throw new InvalidOperationException("The provisioning idempotency response could not be recorded.");
        }
    }

    private async Task FailIdempotencyAsync(
        Guid recordId,
        string errorCode,
        CancellationToken cancellationToken)
    {
        var stored = JsonSerializer.Serialize(new StoredProvisioningOperationResult(null, errorCode));
        if (!await idempotency.FailAsync(recordId, 409, stored, cancellationToken))
        {
            throw new InvalidOperationException("The provisioning capacity rejection could not be recorded.");
        }
    }

    private AuditEntry CreateAudit(
        ProvisioningOperation operation,
        string actorId,
        string correlationId,
        DateTimeOffset occurredAt) =>
        AuditEntry.Create(
            uuidGenerator.New(),
            AuditActorKind.HumanOperator,
            actorId,
            "event-deployment.provisioning-scheduled",
            "provisioning-operation",
            operation.Id.ToString("D"),
            AuditOutcome.Succeeded,
            correlationId,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["deploymentId"] = operation.DeploymentId!.Value.ToString("D"),
                ["revision"] = operation.ApprovedRevision!.Value.ToString(CultureInfo.InvariantCulture),
                ["specificationHash"] = operation.SpecificationHash!,
                ["desiredStateHash"] = operation.DesiredStateHash!,
                ["initialStep"] = operation.CurrentStep
            },
            occurredAt);

    private static byte[] HashRequest(ProvisionApprovedRevisionCommand request) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(
            '\n',
            request.DeploymentId.ToString("D"),
            request.Revision.ToString(CultureInfo.InvariantCulture),
            request.SpecificationHash,
            request.PreviewHash)));

    private sealed record StoredProvisioningOperationResult(Guid? OperationId, string? ErrorCode);

    private static ApplicationError Conflict(string code, string message) =>
        new(code, ApplicationErrorCategory.Conflict, message);

    private static CommandResult<ProvisioningOperationView> Failed(ApplicationError error) =>
        CommandResult<ProvisioningOperationView>.Failed(error);

    private static CommandResult<ProvisioningOperationView> Succeeded(ProvisioningOperation operation) =>
        CommandResult<ProvisioningOperationView>.Succeeded(ProvisioningOperationView.From(operation));
}

public sealed class ProvisioningOperationQueryHandler(
    ActivePartnerDeploymentAccess access,
    ActivePartnerManagedInstanceAccess managedInstanceAccess,
    IProvisioningOperationRepository operations,
    IUnitOfWork unitOfWork,
    IAuditWriter auditWriter,
    ICurrentActor currentActor,
    IRequestContext requestContext,
    IUuidGenerator uuidGenerator,
    IClock clock)
    : IRequestHandler<GetProvisioningOperationQuery, CommandResult<ProvisioningOperationView>>,
      IRequestHandler<RequestProvisioningOperationCancellationCommand, CommandResult<ProvisioningOperationView>>
{
    public async Task<CommandResult<ProvisioningOperationView>> Handle(
        GetProvisioningOperationQuery request,
        CancellationToken cancellationToken)
    {
        await new OperationIdValidator<GetProvisioningOperationQuery>(value => value.OperationId)
            .ValidateAndThrowAsync(request, cancellationToken);
        return await LoadOwnedAsync(request.OperationId, cancellationToken);
    }

    public async Task<CommandResult<ProvisioningOperationView>> Handle(
        RequestProvisioningOperationCancellationCommand request,
        CancellationToken cancellationToken)
    {
        await new OperationIdValidator<RequestProvisioningOperationCancellationCommand>(
                value => value.OperationId)
            .ValidateAndThrowAsync(request, cancellationToken);
        var loaded = await LoadOwnedEntityAsync(request.OperationId, cancellationToken);
        if (!loaded.IsSuccess)
        {
            return CommandResult<ProvisioningOperationView>.Failed(loaded.Error!);
        }

        var operation = loaded.Value!;
        var isManagedLifecycle = ManagedInstanceLifecycleOperationPolicy.IsLifecycle(operation.Kind);
        if (isManagedLifecycle
            && (operation.Status is ProvisioningOperationStatus.Pending or ProvisioningOperationStatus.Running
                || operation.ReconciliationStatus == OperationReconciliationStatus.Drifted)
            && !ManagedInstanceLifecycleOperationPolicy.CanRequestCancellation(operation))
        {
            return CommandResult<ProvisioningOperationView>.Failed(new ApplicationError(
                ManagedInstanceLifecycleOperationPolicy.ReconciliationRequiredErrorCode,
                ApplicationErrorCategory.Conflict,
                "A lifecycle operation can only be cancelled while pending before any provider dispatch attempt starts; later states require reconciliation."));
        }

        if (operation.Status is ProvisioningOperationStatus.Succeeded
            or ProvisioningOperationStatus.Failed
            or ProvisioningOperationStatus.Cancelled)
        {
            return CommandResult<ProvisioningOperationView>.Failed(new ApplicationError(
                "operation_terminal",
                ApplicationErrorCategory.Conflict,
                "A terminal operation cannot be cancelled."));
        }

        if (isManagedLifecycle)
        {
            var cancelledAt = clock.UtcNow;
            await unitOfWork.ExecuteInTransactionAsync(
                async transactionCancellationToken =>
                {
                    operation.Cancel(cancelledAt);
                    await auditWriter.AppendAsync(
                        AuditEntry.Create(
                            uuidGenerator.New(),
                            AuditActorKind.HumanOperator,
                            currentActor.Subject!,
                            "provisioning-operation.cancelled-before-dispatch",
                            "provisioning-operation",
                            operation.Id.ToString("D"),
                            AuditOutcome.Succeeded,
                            requestContext.CorrelationId,
                            TargetMetadata(operation),
                            cancelledAt),
                        transactionCancellationToken);
                },
                cancellationToken);
            return CommandResult<ProvisioningOperationView>.Succeeded(
                ProvisioningOperationView.From(operation));
        }

        if (operation.CancellationRequestedAt is null)
        {
            var now = clock.UtcNow;
            await unitOfWork.ExecuteInTransactionAsync(
                async transactionCancellationToken =>
                {
                    operation.RequestCancellation(now);
                    await auditWriter.AppendAsync(
                        AuditEntry.Create(
                            uuidGenerator.New(),
                            AuditActorKind.HumanOperator,
                            currentActor.Subject!,
                            "provisioning-operation.cancellation-requested",
                            "provisioning-operation",
                            operation.Id.ToString("D"),
                            AuditOutcome.Succeeded,
                            requestContext.CorrelationId,
                            TargetMetadata(operation),
                            now),
                        transactionCancellationToken);
                },
                cancellationToken);
        }

        return CommandResult<ProvisioningOperationView>.Succeeded(
            ProvisioningOperationView.From(operation));
    }

    private async Task<CommandResult<ProvisioningOperationView>> LoadOwnedAsync(
        Guid operationId,
        CancellationToken cancellationToken)
    {
        var loaded = await LoadOwnedEntityAsync(operationId, cancellationToken);
        return loaded.IsSuccess
            ? CommandResult<ProvisioningOperationView>.Succeeded(
                ProvisioningOperationView.From(loaded.Value!))
            : CommandResult<ProvisioningOperationView>.Failed(loaded.Error!);
    }

    private async Task<CommandResult<ProvisioningOperation>> LoadOwnedEntityAsync(
        Guid operationId,
        CancellationToken cancellationToken)
    {
        var operation = await operations.GetByIdAsync(operationId, cancellationToken);
        if (operation is null)
        {
            return NotFound();
        }

        if (operation.DeploymentId is { } deploymentId)
        {
            var context = await access.GetDeploymentContextAsync(deploymentId, cancellationToken);
            return context.IsSuccess
                ? CommandResult<ProvisioningOperation>.Succeeded(operation)
                : NotFound();
        }

        if (operation.ManagedEventInstanceId is { } managedEventInstanceId)
        {
            var context = await managedInstanceAccess.GetInstanceContextAsync(
                managedEventInstanceId,
                cancellationToken);
            return context.IsSuccess
                ? CommandResult<ProvisioningOperation>.Succeeded(operation)
                : NotFound();
        }

        return NotFound();
    }

    private static IReadOnlyDictionary<string, string> TargetMetadata(ProvisioningOperation operation)
    {
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["currentStep"] = operation.CurrentStep
        };
        if (operation.DeploymentId is { } deploymentId)
        {
            metadata["deploymentId"] = deploymentId.ToString("D");
        }

        if (operation.ManagedEventInstanceId is { } managedEventInstanceId)
        {
            metadata["managedEventInstanceId"] = managedEventInstanceId.ToString("D");
        }

        return metadata;
    }

    private static CommandResult<ProvisioningOperation> NotFound() =>
        CommandResult<ProvisioningOperation>.Failed(new ApplicationError(
            "operation_not_found",
            ApplicationErrorCategory.NotFound,
            "The provisioning operation was not found."));
}

internal sealed class ProvisionApprovedRevisionCommandValidator
    : AbstractValidator<ProvisionApprovedRevisionCommand>
{
    public ProvisionApprovedRevisionCommandValidator()
    {
        RuleFor(request => request.DeploymentId).NotEmpty();
        RuleFor(request => request.Revision).GreaterThan(0);
        RuleFor(request => request.SpecificationHash).Matches("^[0-9a-f]{64}$");
        RuleFor(request => request.PreviewHash).Matches("^[0-9a-f]{64}$");
        RuleFor(request => request.IdempotencyKey)
            .NotEmpty()
            .MaximumLength(200)
            .Must(value => value.All(character => character is >= '!' and <= '~'));
    }
}

internal sealed class OperationIdValidator<T> : AbstractValidator<T>
{
    public OperationIdValidator(Expression<Func<T, Guid>> selector) => RuleFor(selector).NotEmpty();
}
