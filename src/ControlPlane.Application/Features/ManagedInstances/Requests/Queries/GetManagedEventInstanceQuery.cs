// ABOUTME: Defines the managed Event instance detail query request.
// ABOUTME: Preserves its MediatR response and resource-authorization classification.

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
public sealed record GetManagedEventInstanceQuery(Guid ManagedEventInstanceId)
    : IRequest<CommandResult<ManagedEventInstanceView>>, IAuthorizedRequest;

