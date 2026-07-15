// ABOUTME: Defines managed Event instance adoption and provider-binding mutation requests.
// ABOUTME: Preserves MediatR response types and resource-authorization request metadata.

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
public sealed record AdoptExistingEventInstanceCommand(
    Guid CustomerAccountId,
    string DisplayName,
    EventDeploymentMode EventDeploymentMode,
    ManagedEventEnvironment Environment,
    Uri PublicEndpoint)
    : IRequest<CommandResult<ManagedEventInstanceView>>, IAuthorizedRequest;


public sealed record BindExistingCoolifyResourcesCommand(
    Guid ManagedEventInstanceId,
    Guid InfrastructureConnectionId,
    string ServerUuid,
    string ProjectUuid,
    string EnvironmentUuid,
    string ServiceUuid)
    : IRequest<CommandResult<IReadOnlyList<ManagedInstanceProviderResourceBindingView>>>,
      IAuthorizedRequest;

