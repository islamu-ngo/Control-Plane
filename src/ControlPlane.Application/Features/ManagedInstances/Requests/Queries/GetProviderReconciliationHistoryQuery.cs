// ABOUTME: Defines the managed-instance provider reconciliation history query.
// ABOUTME: Preserves bounded history input, MediatR response, and authorization metadata.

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
public sealed record GetProviderReconciliationHistoryQuery(
    Guid ManagedEventInstanceId,
    int MaximumCount)
    : IRequest<CommandResult<ProviderReconciliationHistoryView>>, IAuthorizedRequest;

