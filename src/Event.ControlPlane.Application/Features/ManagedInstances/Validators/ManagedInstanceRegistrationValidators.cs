// ABOUTME: Validates managed-instance registration challenge and completion requests.
// ABOUTME: Keeps validators manually constructed by handlers and preserves all protocol rules.

using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Observability;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Registration;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.ManagedInstances;
internal sealed class IssueManagedInstanceRegistrationChallengeCommandValidator
    : AbstractValidator<IssueManagedInstanceRegistrationChallengeCommand>
{
    public IssueManagedInstanceRegistrationChallengeCommandValidator()
    {
        RuleFor(request => request.ManagedEventInstanceId).Must(value => value.Version == 7);
    }
}

internal sealed class CompleteManagedInstanceRegistrationCommandValidator
    : AbstractValidator<CompleteManagedInstanceRegistrationCommand>
{
    public CompleteManagedInstanceRegistrationCommandValidator()
    {
        RuleFor(request => request.ManagedEventInstanceId).Must(value => value.Version == 7);
        RuleFor(request => request.RegistrationAttemptId).Must(value => value.Version == 7);
        RuleFor(request => request.EventInstanceId).Must(value => value.Version == 7);
        RuleFor(request => request.RegistrationToken).NotEmpty().MaximumLength(256);
        RuleFor(request => request.RequestHash).Must(IsSha256);
        RuleFor(request => request.ManagementApiVersion).NotEmpty().MaximumLength(50);
        RuleFor(request => request.EventVersion).NotEmpty().MaximumLength(100);
        RuleFor(request => request.DeploymentMode).IsInEnum();
        RuleFor(request => request.EventToControlPlaneCredential).NotNull().SetValidator(new CredentialValidator());
        RuleFor(request => request.ControlPlaneToEventCredential).NotNull().SetValidator(new CredentialValidator());
    }

    private static bool IsSha256(string value) =>
        value is { Length: 64 }
        && value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    private sealed class CredentialValidator : AbstractValidator<ManagedInstanceCredentialInput>
    {
        public CredentialValidator()
        {
            RuleFor(credential => credential.KeyId).NotEmpty().MaximumLength(64);
            RuleFor(credential => credential.Secret).NotEmpty().MaximumLength(512);
            RuleFor(credential => credential.Scopes).NotNull().Must(scopes => scopes.Count is > 0 and <= 5);
            RuleFor(credential => credential.ExpiresAt).Must(value => value.Kind == DateTimeKind.Utc);
        }
    }
}
