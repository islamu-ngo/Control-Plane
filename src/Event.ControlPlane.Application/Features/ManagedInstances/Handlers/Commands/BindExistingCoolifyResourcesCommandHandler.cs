// ABOUTME: Binds verified existing Coolify resources to a managed Event instance.
// ABOUTME: Preserves provider-read validation, ownership checks, transaction boundaries, and audit evidence.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Features.Partners;
using Event.ControlPlane.Application.Features.Operations;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Observability;
using Event.ControlPlane.Domain.Operations;
using Event.ControlPlane.Domain.Registration;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.ManagedInstances;
public sealed class BindExistingCoolifyResourcesCommandHandler(
    ActivePartnerManagedInstanceAccess access,
    IManagedInstanceProviderResourceBindingRepository bindings,
    ICoolifyClient coolifyClient,
    IUnitOfWork unitOfWork,
    IUuidGenerator uuidGenerator,
    IClock clock,
    ICurrentActor currentActor,
    IRequestContext requestContext,
    IAuditWriter auditWriter)
    : IRequestHandler<
        BindExistingCoolifyResourcesCommand,
        CommandResult<IReadOnlyList<ManagedInstanceProviderResourceBindingView>>>
{
    public async Task<CommandResult<IReadOnlyList<ManagedInstanceProviderResourceBindingView>>> Handle(
        BindExistingCoolifyResourcesCommand request,
        CancellationToken cancellationToken)
    {
        await new BindExistingCoolifyResourcesCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var instanceContext = await access.GetInstanceContextAsync(
            request.ManagedEventInstanceId,
            cancellationToken);
        if (!instanceContext.IsSuccess)
        {
            return ManagedEventInstanceFeatureResults.Failed<IReadOnlyList<ManagedInstanceProviderResourceBindingView>>(
                instanceContext.Error!);
        }

        var connection = await access.GetDiscoverableConnectionAsync(
            request.InfrastructureConnectionId,
            instanceContext.Value!.Partner.Id,
            cancellationToken);
        if (!connection.IsSuccess)
        {
            return ManagedEventInstanceFeatureResults.Failed<IReadOnlyList<ManagedInstanceProviderResourceBindingView>>(
                connection.Error!);
        }

        var currentBindings = await bindings.ListByInstanceAsync(
            request.ManagedEventInstanceId,
            cancellationToken);
        if (currentBindings.Count != 0)
        {
            return ManagedEventInstanceFeatureResults.Failed<IReadOnlyList<ManagedInstanceProviderResourceBindingView>>(
                "managed_instance_provider_bindings_exist",
                ApplicationErrorCategory.Conflict,
                "This managed Event instance already has provider resource bindings.");
        }

        var observed = await ObserveAsync(connection.Value!, request, cancellationToken);
        if (!observed.IsSuccess)
        {
            return ManagedEventInstanceFeatureResults.Failed<IReadOnlyList<ManagedInstanceProviderResourceBindingView>>(
                observed.Error!);
        }

        var now = clock.UtcNow;
        var created = await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var attemptBindings = CreateBindings(request, now);
                foreach (var binding in attemptBindings)
                {
                    await bindings.AddAsync(binding, transactionCancellationToken);
                }

                await auditWriter.AppendAsync(
                    AuditEntry.Create(
                        uuidGenerator.New(),
                        AuditActorKind.HumanOperator,
                        currentActor.Subject!,
                        "managed-event-instance.provider-resources-bound",
                        "managed-event-instance",
                        request.ManagedEventInstanceId.ToString("D"),
                        AuditOutcome.Succeeded,
                        requestContext.CorrelationId,
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["infrastructureConnectionId"] = request.InfrastructureConnectionId.ToString("D"),
                            ["resourceCount"] = attemptBindings.Count.ToString(
                                System.Globalization.CultureInfo.InvariantCulture)
                        },
                        now),
                    transactionCancellationToken);
                return attemptBindings;
            },
            cancellationToken);
        return CommandResult<IReadOnlyList<ManagedInstanceProviderResourceBindingView>>.Succeeded(
            created.Select(ManagedInstanceProviderResourceBindingView.From).ToArray());
    }

    private async Task<CommandResult<bool>> ObserveAsync(
        InfrastructureConnection connection,
        BindExistingCoolifyResourcesCommand request,
        CancellationToken cancellationToken)
    {
        var credential = new ConnectorCredentialReference(connection.RequireCredentialReference());
        var serversTask = coolifyClient.ListServersAsync(connection.Endpoint, credential, cancellationToken);
        var projectsTask = coolifyClient.ListProjectsAsync(connection.Endpoint, credential, cancellationToken);
        var servicesTask = coolifyClient.ListServicesAsync(connection.Endpoint, credential, cancellationToken);
        await Task.WhenAll(serversTask, projectsTask, servicesTask);
        var servers = await serversTask;
        var projects = await projectsTask;
        var services = await servicesTask;
        if (!servers.IsSuccess || !projects.IsSuccess || !services.IsSuccess)
        {
            return ManagedEventInstanceFeatureResults.Failed<bool>(
                servers.Error ?? projects.Error ?? services.Error!);
        }

        var environments = await coolifyClient.ListEnvironmentsAsync(
            connection.Endpoint,
            request.ProjectUuid,
            credential,
            cancellationToken);
        if (!environments.IsSuccess)
        {
            return ManagedEventInstanceFeatureResults.Failed<bool>(environments.Error!);
        }

        var server = servers.Value!.Where(value => value.Uuid == request.ServerUuid).ToArray();
        var project = projects.Value!.Where(value => value.Uuid == request.ProjectUuid).ToArray();
        var environment = environments.Value!
            .Where(value => value.Uuid == request.EnvironmentUuid
                && value.ProjectUuid == request.ProjectUuid)
            .ToArray();
        var service = services.Value!.Where(value => value.Uuid == request.ServiceUuid).ToArray();
        if (server.Length != 1
            || project.Length != 1
            || environment.Length != 1
            || service.Length != 1
            || service[0].ServerId != server[0].Id
            || service[0].EnvironmentId != environment[0].Id)
        {
            return ManagedEventInstanceFeatureResults.Failed<bool>(
                "coolify_resource_binding_mismatch",
                ApplicationErrorCategory.Conflict,
                "The selected Coolify resources do not form one discoverable Event placement.");
        }

        return CommandResult<bool>.Succeeded(true);
    }

    private IReadOnlyList<ManagedInstanceProviderResourceBinding> CreateBindings(
        BindExistingCoolifyResourcesCommand request,
        DateTimeOffset observedAt) =>
        [
            CreateBinding(request, ManagedInstanceProviderResourceKind.Server,
                ManagedInstanceProviderResourceRole.Placement, request.ServerUuid, observedAt),
            CreateBinding(request, ManagedInstanceProviderResourceKind.Project,
                ManagedInstanceProviderResourceRole.Placement, request.ProjectUuid, observedAt),
            CreateBinding(request, ManagedInstanceProviderResourceKind.Environment,
                ManagedInstanceProviderResourceRole.Placement, request.EnvironmentUuid, observedAt),
            CreateBinding(request, ManagedInstanceProviderResourceKind.Service,
                ManagedInstanceProviderResourceRole.Runtime, request.ServiceUuid, observedAt)
        ];

    private ManagedInstanceProviderResourceBinding CreateBinding(
        BindExistingCoolifyResourcesCommand request,
        ManagedInstanceProviderResourceKind kind,
        ManagedInstanceProviderResourceRole role,
        string externalReference,
        DateTimeOffset observedAt) =>
        ManagedInstanceProviderResourceBinding.Create(
            uuidGenerator.New(),
            request.ManagedEventInstanceId,
            request.InfrastructureConnectionId,
            kind,
            role,
            externalReference,
            ProviderResourceOwnership.PreExisting,
            null,
            observedAt);
}
