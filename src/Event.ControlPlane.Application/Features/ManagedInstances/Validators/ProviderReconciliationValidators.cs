// ABOUTME: Validates managed-instance provider reconciliation commands and history queries.
// ABOUTME: Keeps validators manually constructed by handlers and preserves all bounds.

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
