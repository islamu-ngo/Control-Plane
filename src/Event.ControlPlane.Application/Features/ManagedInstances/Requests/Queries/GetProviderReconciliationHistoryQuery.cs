// ABOUTME: Defines the managed-instance provider reconciliation history query.
// ABOUTME: Preserves bounded history input, MediatR response, and authorization metadata.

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
public sealed record GetProviderReconciliationHistoryQuery(
    Guid ManagedEventInstanceId,
    int MaximumCount)
    : IRequest<CommandResult<ProviderReconciliationHistoryView>>, IAuthorizedRequest;

