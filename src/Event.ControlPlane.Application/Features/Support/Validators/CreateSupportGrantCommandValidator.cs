// ABOUTME: Validates support-grant scope, ticket, reason, mode, actions, and expiry input.
// ABOUTME: Retains manual construction by the support grant handler.

using Event.ControlPlane.Domain.Support;
using FluentValidation;

namespace Event.ControlPlane.Application.Features.Support;

internal sealed class CreateSupportGrantCommandValidator : AbstractValidator<CreateSupportGrantCommand>
{
    public CreateSupportGrantCommandValidator()
    {
        RuleFor(request => request.CustomerAccountId).Must(BeVersion7);
        RuleFor(request => request.ManagedEventInstanceId).Must(BeVersion7);
        RuleFor(request => request.TicketReference).NotEmpty().MinimumLength(3).MaximumLength(200);
        RuleFor(request => request.Reason).NotEmpty().MinimumLength(10).MaximumLength(1_000);
        RuleFor(request => request.AccessMode).IsInEnum();
        RuleFor(request => request.Actions).NotNull().Must(actions => actions.Count is >= 1 and <= 3);
        RuleForEach(request => request.Actions).IsInEnum();
        RuleFor(request => request).Must(request =>
            request.AccessMode != SupportAccessMode.ReadOnly
            || !request.Actions.Contains(SupportGrantAction.ReconcileManagedInstanceStatus));
        RuleFor(request => request.ExpiresAt).NotEmpty();
    }

    private static bool BeVersion7(Guid value) => value.Version == 7;
}
