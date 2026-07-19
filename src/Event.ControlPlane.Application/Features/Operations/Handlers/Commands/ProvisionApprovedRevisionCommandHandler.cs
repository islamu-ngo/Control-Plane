// ABOUTME: Schedules exact approved deployment revisions before provider effects begin.
// ABOUTME: Commits the operation, first typed step, audit, and idempotent replay evidence atomically.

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
        var partnerAccountId = context.Value.Partner.Id;
        var customerAccountId = context.Value.Customer.Id;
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

                await capacity.AcquireLockAsync(partnerAccountId, transactionCancellationToken);
                var partner = await partnerAccounts.ReloadAsync(
                    partnerAccountId,
                    transactionCancellationToken);
                var customer = await customerAccounts.ReloadAsync(
                    customerAccountId,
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
