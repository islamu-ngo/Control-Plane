// ABOUTME: Validates approved-revision provisioning and operation identifier requests.
// ABOUTME: Keeps validators manually constructed by handlers and preserves every existing rule.

using System.Globalization;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ControlPlane.Application.Abstractions;
using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using ControlPlane.Application.Features.Deployments;
using ControlPlane.Application.Features.ManagedInstances;
using ControlPlane.Application.Features.Partners;
using ControlPlane.Application.Persistence;
using ControlPlane.Domain.Deployments;
using ControlPlane.Domain.Evidence;
using ControlPlane.Domain.Operations;
using FluentValidation;
using MediatR;

namespace ControlPlane.Application.Features.Operations;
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
