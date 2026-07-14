// ABOUTME: Executes allowlisted Coolify reads only for enabled and currently validated partner connections.
// ABOUTME: Delegates provider mapping to Infrastructure and returns stable secret-free Application summaries.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Infrastructure;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.InfrastructureConnections;

public sealed class CoolifyDiscoveryQueryHandler(
    ActivePartnerConnectionAccess access,
    ICoolifyClient coolifyClient)
    : IRequestHandler<GetCoolifyConnectionQuery, CommandResult<InfrastructureConnectionView>>,
      IRequestHandler<ListCoolifyProjectsQuery, CommandResult<IReadOnlyList<CoolifyProjectSummary>>>,
      IRequestHandler<ListCoolifyEnvironmentsQuery, CommandResult<IReadOnlyList<CoolifyEnvironmentSummary>>>,
      IRequestHandler<ListCoolifyServicesQuery, CommandResult<IReadOnlyList<CoolifyServiceSummary>>>,
      IRequestHandler<
          ListCoolifyRunningDeploymentsQuery,
          CommandResult<IReadOnlyList<CoolifyRunningDeploymentSummary>>>,
      IRequestHandler<ListCoolifyServersQuery, CommandResult<IReadOnlyList<CoolifyServerSummary>>>
{
    public async Task<CommandResult<InfrastructureConnectionView>> Handle(
        GetCoolifyConnectionQuery request,
        CancellationToken cancellationToken)
    {
        await ValidateIdAsync(request, command => command.ConnectionId, cancellationToken);
        var connection = await access.GetConnectionAsync(request.ConnectionId, cancellationToken);
        return connection.IsSuccess
            ? CommandResult<InfrastructureConnectionView>.Succeeded(
                InfrastructureConnectionView.From(connection.Value!))
            : CommandResult<InfrastructureConnectionView>.Failed(connection.Error!);
    }

    public async Task<CommandResult<IReadOnlyList<CoolifyProjectSummary>>> Handle(
        ListCoolifyProjectsQuery request,
        CancellationToken cancellationToken)
    {
        await ValidateIdAsync(request, command => command.ConnectionId, cancellationToken);
        var connection = await GetDiscoverableConnectionAsync(
            request.ConnectionId,
            cancellationToken,
            CoolifyCapabilityNames.ProjectsRead);
        return connection.IsSuccess
            ? await coolifyClient.ListProjectsAsync(
                connection.Value!.Endpoint,
                Credential(connection.Value),
                cancellationToken)
            : CommandResult<IReadOnlyList<CoolifyProjectSummary>>.Failed(connection.Error!);
    }

    public async Task<CommandResult<IReadOnlyList<CoolifyEnvironmentSummary>>> Handle(
        ListCoolifyEnvironmentsQuery request,
        CancellationToken cancellationToken)
    {
        await new ListCoolifyEnvironmentsQueryValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var connection = await GetDiscoverableConnectionAsync(
            request.ConnectionId,
            cancellationToken,
            CoolifyCapabilityNames.EnvironmentsRead);
        return connection.IsSuccess
            ? await coolifyClient.ListEnvironmentsAsync(
                connection.Value!.Endpoint,
                request.ProjectUuid,
                Credential(connection.Value),
                cancellationToken)
            : CommandResult<IReadOnlyList<CoolifyEnvironmentSummary>>.Failed(connection.Error!);
    }

    public async Task<CommandResult<IReadOnlyList<CoolifyServiceSummary>>> Handle(
        ListCoolifyServicesQuery request,
        CancellationToken cancellationToken)
    {
        await ValidateIdAsync(request, command => command.ConnectionId, cancellationToken);
        var connection = await GetDiscoverableConnectionAsync(
            request.ConnectionId,
            cancellationToken,
            CoolifyCapabilityNames.ServicesRead);
        return connection.IsSuccess
            ? await coolifyClient.ListServicesAsync(
                connection.Value!.Endpoint,
                Credential(connection.Value),
                cancellationToken)
            : CommandResult<IReadOnlyList<CoolifyServiceSummary>>.Failed(connection.Error!);
    }

    public async Task<CommandResult<IReadOnlyList<CoolifyRunningDeploymentSummary>>> Handle(
        ListCoolifyRunningDeploymentsQuery request,
        CancellationToken cancellationToken)
    {
        await ValidateIdAsync(request, command => command.ConnectionId, cancellationToken);
        var connection = await GetDiscoverableConnectionAsync(
            request.ConnectionId,
            cancellationToken,
            CoolifyCapabilityNames.DeploymentsRead);
        return connection.IsSuccess
            ? await coolifyClient.ListRunningDeploymentsAsync(
                connection.Value!.Endpoint,
                Credential(connection.Value),
                cancellationToken)
            : CommandResult<IReadOnlyList<CoolifyRunningDeploymentSummary>>.Failed(connection.Error!);
    }

    public async Task<CommandResult<IReadOnlyList<CoolifyServerSummary>>> Handle(
        ListCoolifyServersQuery request,
        CancellationToken cancellationToken)
    {
        await ValidateIdAsync(request, command => command.ConnectionId, cancellationToken);
        var connection = await GetDiscoverableConnectionAsync(
            request.ConnectionId,
            cancellationToken,
            CoolifyCapabilityNames.ServersRead);
        return connection.IsSuccess
            ? await coolifyClient.ListServersAsync(
                connection.Value!.Endpoint,
                Credential(connection.Value),
                cancellationToken)
            : CommandResult<IReadOnlyList<CoolifyServerSummary>>.Failed(connection.Error!);
    }

    private async Task<CommandResult<InfrastructureConnection>> GetDiscoverableConnectionAsync(
        Guid connectionId,
        CancellationToken cancellationToken,
        string requiredCapability) =>
        await access.GetConnectionWithCapabilitiesAsync(
            connectionId,
            cancellationToken,
            requiredCapability);

    private static ConnectorCredentialReference Credential(InfrastructureConnection connection) =>
        new(connection.CredentialReference);

    private static Task ValidateIdAsync<TRequest>(
        TRequest request,
        System.Linq.Expressions.Expression<Func<TRequest, Guid>> selectId,
        CancellationToken cancellationToken) =>
        new ConnectionIdCommandValidator<TRequest>(selectId)
            .ValidateAndThrowAsync(request, cancellationToken);
}

internal sealed class ListCoolifyEnvironmentsQueryValidator
    : AbstractValidator<ListCoolifyEnvironmentsQuery>
{
    public ListCoolifyEnvironmentsQueryValidator()
    {
        RuleFor(request => request.ConnectionId).Must(value => value.Version == 7);
        RuleFor(request => request.ProjectUuid).NotEmpty().MaximumLength(200);
    }
}
