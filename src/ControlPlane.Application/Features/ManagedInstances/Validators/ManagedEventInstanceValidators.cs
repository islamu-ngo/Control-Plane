// ABOUTME: Validates managed Event instance adoption, detail, and provider-binding requests.
// ABOUTME: Keeps validators manually constructed by their handlers and preserves all existing rules.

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
internal sealed class AdoptExistingEventInstanceCommandValidator
    : AbstractValidator<AdoptExistingEventInstanceCommand>
{
    public AdoptExistingEventInstanceCommandValidator()
    {
        RuleFor(request => request.CustomerAccountId).Must(value => value.Version == 7);
        RuleFor(request => request.DisplayName).NotEmpty().MaximumLength(200);
        RuleFor(request => request.EventDeploymentMode).IsInEnum();
        RuleFor(request => request.Environment).IsInEnum();
        RuleFor(request => request.PublicEndpoint)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(value => value.IsAbsoluteUri
                && value.Scheme == Uri.UriSchemeHttps
                && string.IsNullOrEmpty(value.UserInfo)
                && value.AbsolutePath == "/"
                && string.IsNullOrEmpty(value.Query)
                && string.IsNullOrEmpty(value.Fragment));
    }
}

internal sealed class GetManagedEventInstanceQueryValidator
    : AbstractValidator<GetManagedEventInstanceQuery>
{
    public GetManagedEventInstanceQueryValidator()
    {
        RuleFor(request => request.ManagedEventInstanceId).Must(value => value.Version == 7);
    }
}

internal sealed class BindExistingCoolifyResourcesCommandValidator
    : AbstractValidator<BindExistingCoolifyResourcesCommand>
{
    public BindExistingCoolifyResourcesCommandValidator()
    {
        RuleFor(request => request.ManagedEventInstanceId).Must(value => value.Version == 7);
        RuleFor(request => request.InfrastructureConnectionId).Must(value => value.Version == 7);
        RuleFor(request => request.ServerUuid).NotEmpty().MaximumLength(200);
        RuleFor(request => request.ProjectUuid).NotEmpty().MaximumLength(200);
        RuleFor(request => request.EnvironmentUuid).NotEmpty().MaximumLength(200);
        RuleFor(request => request.ServiceUuid).NotEmpty().MaximumLength(200);
    }
}
