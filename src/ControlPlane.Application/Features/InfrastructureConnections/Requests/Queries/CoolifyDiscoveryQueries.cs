// ABOUTME: Defines focused partner-scoped queries for safe Coolify connection state and discovery summaries.
// ABOUTME: Excludes provider DTOs, credentials, databases, resources, and historical deployment claims.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using ControlPlane.Application.Infrastructure;
using MediatR;

namespace ControlPlane.Application.Features.InfrastructureConnections;

public sealed record GetCoolifyConnectionQuery(Guid ConnectionId)
    : IRequest<CommandResult<InfrastructureConnectionView>>, IAuthorizedRequest;

public sealed record ListCoolifyProjectsQuery(Guid ConnectionId)
    : IRequest<CommandResult<IReadOnlyList<CoolifyProjectSummary>>>, IAuthorizedRequest;

public sealed record ListCoolifyEnvironmentsQuery(Guid ConnectionId, string ProjectUuid)
    : IRequest<CommandResult<IReadOnlyList<CoolifyEnvironmentSummary>>>, IAuthorizedRequest;

public sealed record ListCoolifyServicesQuery(Guid ConnectionId)
    : IRequest<CommandResult<IReadOnlyList<CoolifyServiceSummary>>>, IAuthorizedRequest;

public sealed record ListCoolifyRunningDeploymentsQuery(Guid ConnectionId)
    : IRequest<CommandResult<IReadOnlyList<CoolifyRunningDeploymentSummary>>>, IAuthorizedRequest;

public sealed record ListCoolifyServersQuery(Guid ConnectionId)
    : IRequest<CommandResult<IReadOnlyList<CoolifyServerSummary>>>, IAuthorizedRequest;
