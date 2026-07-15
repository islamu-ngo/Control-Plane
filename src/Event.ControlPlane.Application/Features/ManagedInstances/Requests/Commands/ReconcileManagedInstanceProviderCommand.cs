// ABOUTME: Defines the managed-instance provider reconciliation mutation request.
// ABOUTME: Preserves its MediatR response and resource-authorization classification.

using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Observability;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Observability;
using Event.ControlPlane.Domain.Operations;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.ManagedInstances;
public sealed record ReconcileManagedInstanceProviderCommand(Guid ManagedEventInstanceId)
    : IRequest<CommandResult<ProviderReconciliationView>>, IAuthorizedRequest;

