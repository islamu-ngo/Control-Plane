// ABOUTME: Reads partner-owned provisioning operations and records cancellation requests.
// ABOUTME: Preserves the existing combined handler behavior, authorization, audit, and transaction boundaries.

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
            var operationId = operation.Id;
            return await unitOfWork.ExecuteInTransactionAsync(
                async transactionCancellationToken =>
                {
                    var lockedOperation = await operations.ReloadAsync(
                        operationId,
                        transactionCancellationToken)
                        ?? throw new InvalidOperationException(
                            "The provisioning operation no longer exists.");
                    lockedOperation.Cancel(cancelledAt);
                    await auditWriter.AppendAsync(
                        AuditEntry.Create(
                            uuidGenerator.New(),
                            AuditActorKind.HumanOperator,
                            currentActor.Subject!,
                            "provisioning-operation.cancelled-before-dispatch",
                            "provisioning-operation",
                            lockedOperation.Id.ToString("D"),
                            AuditOutcome.Succeeded,
                            requestContext.CorrelationId,
                            TargetMetadata(lockedOperation),
                            cancelledAt),
                        transactionCancellationToken);
                    return CommandResult<ProvisioningOperationView>.Succeeded(
                        ProvisioningOperationView.From(lockedOperation));
                },
                cancellationToken);
        }

        if (operation.CancellationRequestedAt is null)
        {
            var now = clock.UtcNow;
            var operationId = operation.Id;
            return await unitOfWork.ExecuteInTransactionAsync(
                async transactionCancellationToken =>
                {
                    var lockedOperation = await operations.ReloadAsync(
                        operationId,
                        transactionCancellationToken)
                        ?? throw new InvalidOperationException(
                            "The provisioning operation no longer exists.");
                    lockedOperation.RequestCancellation(now);
                    await auditWriter.AppendAsync(
                        AuditEntry.Create(
                            uuidGenerator.New(),
                            AuditActorKind.HumanOperator,
                            currentActor.Subject!,
                            "provisioning-operation.cancellation-requested",
                            "provisioning-operation",
                            lockedOperation.Id.ToString("D"),
                            AuditOutcome.Succeeded,
                            requestContext.CorrelationId,
                            TargetMetadata(lockedOperation),
                            now),
                        transactionCancellationToken);
                    return CommandResult<ProvisioningOperationView>.Succeeded(
                        ProvisioningOperationView.From(lockedOperation));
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
