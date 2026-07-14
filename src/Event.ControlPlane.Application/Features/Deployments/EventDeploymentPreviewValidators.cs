// ABOUTME: Manually validates deployment preview and approval command envelopes before handler work.
// ABOUTME: Keeps UUIDv7, revision, display-name, and exact hash bounds explicit at the Application boundary.

using System.Linq.Expressions;
using FluentValidation;

namespace Event.ControlPlane.Application.Features.Deployments;

internal sealed class CreateEventDeploymentPreviewCommandValidator
    : AbstractValidator<CreateEventDeploymentPreviewCommand>
{
    public CreateEventDeploymentPreviewCommandValidator()
    {
        RuleFor(request => request.CustomerAccountId).Must(value => value.Version == 7);
        RuleFor(request => request.InfrastructureConnectionId).Must(value => value.Version == 7);
        RuleFor(request => request.DisplayName).NotEmpty().MaximumLength(200);
        RuleFor(request => request.Specification).NotNull();
    }
}

internal sealed class UpdateEventDeploymentPreviewCommandValidator
    : AbstractValidator<UpdateEventDeploymentPreviewCommand>
{
    public UpdateEventDeploymentPreviewCommandValidator()
    {
        RuleFor(request => request.DeploymentId).Must(value => value.Version == 7);
        RuleFor(request => request.Specification).NotNull();
    }
}

internal sealed class ApproveEventDeploymentRevisionCommandValidator
    : AbstractValidator<ApproveEventDeploymentRevisionCommand>
{
    public ApproveEventDeploymentRevisionCommandValidator()
    {
        RuleFor(request => request.DeploymentId).Must(value => value.Version == 7);
        RuleFor(request => request.Revision).GreaterThan(0);
        RuleFor(request => request.SpecificationHash).Must(IsSha256);
        RuleFor(request => request.PreviewHash).Must(IsSha256);
    }

    private static bool IsSha256(string value) =>
        value is { Length: 64 }
        && value.All(character =>
            char.IsAsciiDigit(character) || character is >= 'a' and <= 'f');
}

internal sealed class GetEventDeploymentRevisionQueryValidator
    : AbstractValidator<GetEventDeploymentRevisionQuery>
{
    public GetEventDeploymentRevisionQueryValidator()
    {
        RuleFor(request => request.DeploymentId).Must(value => value.Version == 7);
        RuleFor(request => request.Revision).GreaterThan(0);
    }
}

internal sealed class DeploymentIdValidator<TRequest> : AbstractValidator<TRequest>
{
    public DeploymentIdValidator(Expression<Func<TRequest, Guid>> selectId)
    {
        RuleFor(selectId).Must(value => value.Version == 7);
    }
}
