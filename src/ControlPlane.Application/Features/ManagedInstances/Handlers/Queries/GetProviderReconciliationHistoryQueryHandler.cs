// ABOUTME: Reads bounded partner-owned provider reconciliation history for a managed instance.
// ABOUTME: Preserves manual validation, authorization facts, freshness, and secret-free projection.

using System.Security.Cryptography;
using System.Text;
using ControlPlane.Application.Abstractions;
using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using ControlPlane.Application.Features.Deployments;
using ControlPlane.Application.Infrastructure;
using ControlPlane.Application.Observability;
using ControlPlane.Application.Persistence;
using ControlPlane.Application.Security;
using ControlPlane.Domain.Evidence;
using ControlPlane.Domain.Infrastructure;
using ControlPlane.Domain.Observability;
using ControlPlane.Domain.Operations;
using FluentValidation;
using MediatR;

namespace ControlPlane.Application.Features.ManagedInstances;
public sealed class GetProviderReconciliationHistoryQueryHandler(
    ActivePartnerManagedInstanceAccess access,
    ActivePartnerDeploymentAccess deploymentAccess,
    IProviderReconciliationSnapshotRepository snapshots,
    IClock clock)
    : IRequestHandler<
        GetProviderReconciliationHistoryQuery,
        CommandResult<ProviderReconciliationHistoryView>>
{
    public async Task<CommandResult<ProviderReconciliationHistoryView>> Handle(
        GetProviderReconciliationHistoryQuery request,
        CancellationToken cancellationToken)
    {
        await new GetProviderReconciliationHistoryQueryValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var context = await access.GetInstanceContextAsync(
            request.ManagedEventInstanceId,
            cancellationToken);
        if (!context.IsSuccess)
        {
            return CommandResult<ProviderReconciliationHistoryView>.Failed(context.Error!);
        }

        var history = await snapshots.ListLatestAsync(
            request.ManagedEventInstanceId,
            request.MaximumCount,
            cancellationToken);
        Domain.Infrastructure.InfrastructureConnection? connection = null;
        if (context.Value!.Instance.DeploymentId is { } deploymentId)
        {
            var deploymentContext = await deploymentAccess.GetDeploymentContextAsync(
                deploymentId,
                cancellationToken);
            if (deploymentContext.IsSuccess
                && deploymentContext.Value!.Customer.Id == context.Value.Customer.Id)
            {
                connection = deploymentContext.Value.Connection;
            }
        }

        var canReconcileProvider = connection is not null
            && ActivePartnerDeploymentAccess.EnsureReconcilable(connection) is null;
        var providerOrigin = connection is null
            ? null
            : ReconcileManagedInstanceProviderCommandHandler.ProviderOrigin(connection.Endpoint);
        var viewedAt = clock.UtcNow;
        var items = history.Select(snapshot => ProviderReconciliationView.From(
                snapshot,
                viewedAt,
                canReconcileProvider,
                providerOrigin,
                connection is null
                    ? []
                    : ReconcileManagedInstanceProviderCommandHandler.BuildCapabilities(
                        connection,
                        snapshot.ServiceOwnership,
                        providerOrigin)))
            .ToArray();
        return CommandResult<ProviderReconciliationHistoryView>.Succeeded(
            new(request.ManagedEventInstanceId, canReconcileProvider, items));
    }
}

