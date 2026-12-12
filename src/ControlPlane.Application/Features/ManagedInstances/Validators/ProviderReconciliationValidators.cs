// ABOUTME: Validates managed-instance provider reconciliation commands and history queries.
// ABOUTME: Keeps validators manually constructed by handlers and preserves all bounds.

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
internal sealed class ReconcileManagedInstanceProviderCommandValidator
    : AbstractValidator<ReconcileManagedInstanceProviderCommand>
{
    public ReconcileManagedInstanceProviderCommandValidator() =>
        RuleFor(request => request.ManagedEventInstanceId).Must(value => value.Version == 7);
}

internal sealed class GetProviderReconciliationHistoryQueryValidator
    : AbstractValidator<GetProviderReconciliationHistoryQuery>
{
    public GetProviderReconciliationHistoryQueryValidator()
    {
        RuleFor(request => request.ManagedEventInstanceId).Must(value => value.Version == 7);
        RuleFor(request => request.MaximumCount).InclusiveBetween(1, 100);
    }
}
