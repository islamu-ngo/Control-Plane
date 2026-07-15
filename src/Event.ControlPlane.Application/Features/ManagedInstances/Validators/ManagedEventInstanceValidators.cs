// ABOUTME: Validates managed Event instance adoption, detail, and provider-binding requests.
// ABOUTME: Keeps validators manually constructed by their handlers and preserves all existing rules.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Features.Partners;
using Event.ControlPlane.Application.Features.Operations;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Observability;
using Event.ControlPlane.Domain.Operations;
using Event.ControlPlane.Domain.Registration;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.ManagedInstances;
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
