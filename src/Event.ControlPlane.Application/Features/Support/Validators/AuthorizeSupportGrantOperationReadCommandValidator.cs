// ABOUTME: Validates support grant and provisioning operation identifiers for grant use.
// ABOUTME: Retains manual construction by the grant-use handler.

using FluentValidation;

namespace Event.ControlPlane.Application.Features.Support;

internal sealed class AuthorizeSupportGrantOperationReadCommandValidator
    : AbstractValidator<AuthorizeSupportGrantOperationReadCommand>
{
    public AuthorizeSupportGrantOperationReadCommandValidator()
    {
        RuleFor(request => request.SupportGrantId).Must(value => value.Version == 7);
        RuleFor(request => request.ProvisioningOperationId).Must(value => value.Version == 7);
    }
}
