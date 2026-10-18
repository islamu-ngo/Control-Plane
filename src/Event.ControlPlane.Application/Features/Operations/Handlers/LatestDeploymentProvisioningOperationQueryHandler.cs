// ABOUTME: Loads the latest direct deployment provisioning operation through explicit ownership checks.
// ABOUTME: Returns durable operation state without scheduling or replaying provider work.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Operations;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.Operations;

public sealed class LatestDeploymentProvisioningOperationQueryHandler(
    ActivePartnerDeploymentAccess access,
    IProvisioningOperationRepository operations)
    : IRequestHandler<GetLatestDeploymentProvisioningOperationQuery, CommandResult<ProvisioningOperationView>>
{
    public async Task<CommandResult<ProvisioningOperationView>> Handle(
        GetLatestDeploymentProvisioningOperationQuery request,
        CancellationToken cancellationToken)
    {
        await new DeploymentIdValidator<GetLatestDeploymentProvisioningOperationQuery>(
                value => value.DeploymentId)
            .ValidateAndThrowAsync(request, cancellationToken);
        var context = await access.GetDeploymentContextAsync(request.DeploymentId, cancellationToken);
        if (!context.IsSuccess)
        {
            return CommandResult<ProvisioningOperationView>.Failed(context.Error!);
        }

        var operation = await operations.GetLatestDirectByDeploymentAsync(
            request.DeploymentId,
            cancellationToken);
        return IsDirect(operation, request.DeploymentId)
            ? CommandResult<ProvisioningOperationView>.Succeeded(
                ProvisioningOperationView.From(operation!))
            : CommandResult<ProvisioningOperationView>.Failed(new ApplicationError(
                "operation_not_found",
                ApplicationErrorCategory.NotFound,
                "The provisioning operation was not found."));
    }

    private static bool IsDirect(ProvisioningOperation? operation, Guid deploymentId) =>
        operation is
        {
            DeploymentId: var operationDeploymentId,
            ManagedEventInstanceId: null,
            ClientOnboardingOrderId: null,
            Kind: ProvisioningOperationKind.Provision,
            IdempotencyRecordId: not null
        }
        && operationDeploymentId == deploymentId;
}
