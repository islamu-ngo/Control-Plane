// ABOUTME: Defines managed Event instance adoption and provider-binding mutation requests.
// ABOUTME: Preserves MediatR response types and resource-authorization request metadata.

using ControlPlane.Application.Abstractions;
using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using ControlPlane.Application.Features.Deployments;
using ControlPlane.Application.Features.Partners;
using ControlPlane.Application.Features.Operations;
using ControlPlane.Application.Infrastructure;
using ControlPlane.Application.Persistence;
using ControlPlane.Application.Security;
using ControlPlane.Application.Specifications;
using ControlPlane.Domain.Deployments;
using ControlPlane.Domain.Evidence;
using ControlPlane.Domain.Infrastructure;
using ControlPlane.Domain.Observability;
using ControlPlane.Domain.Operations;
using ControlPlane.Domain.Registration;
using FluentValidation;
using MediatR;

namespace ControlPlane.Application.Features.ManagedInstances;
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

