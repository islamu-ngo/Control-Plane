// ABOUTME: Validates approved-revision provisioning and operation identifier requests.
// ABOUTME: Keeps validators manually constructed by handlers and preserves every existing rule.

using System.Globalization;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Features.Partners;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Operations;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.Operations;
internal sealed class ProvisionApprovedRevisionCommandValidator
    : AbstractValidator<ProvisionApprovedRevisionCommand>
{
    public ProvisionApprovedRevisionCommandValidator()
    {
        RuleFor(request => request.DeploymentId).NotEmpty();
        RuleFor(request => request.Revision).GreaterThan(0);
        RuleFor(request => request.SpecificationHash).Matches("^[0-9a-f]{64}$");
        RuleFor(request => request.PreviewHash).Matches("^[0-9a-f]{64}$");
        RuleFor(request => request.IdempotencyKey)
            .NotEmpty()
            .MaximumLength(200)
            .Must(value => value.All(character => character is >= '!' and <= '~'));
    }
}

internal sealed class OperationIdValidator<T> : AbstractValidator<T>
{
    public OperationIdValidator(Expression<Func<T, Guid>> selector) => RuleFor(selector).NotEmpty();
}
