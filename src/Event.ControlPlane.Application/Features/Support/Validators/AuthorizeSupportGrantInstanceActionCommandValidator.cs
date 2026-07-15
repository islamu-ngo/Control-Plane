// ABOUTME: Validates support grant, managed instance, and action inputs for grant use.
// ABOUTME: Retains manual construction by the grant-use handler.

using FluentValidation;

namespace Event.ControlPlane.Application.Features.Support;

internal sealed class AuthorizeSupportGrantInstanceActionCommandValidator
    : AbstractValidator<AuthorizeSupportGrantInstanceActionCommand>
{
    public AuthorizeSupportGrantInstanceActionCommandValidator()
    {
        RuleFor(request => request.SupportGrantId).Must(value => value.Version == 7);
        RuleFor(request => request.ManagedEventInstanceId).Must(value => value.Version == 7);
        RuleFor(request => request.Action).IsInEnum();
    }
}
