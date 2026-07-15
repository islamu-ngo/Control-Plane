// ABOUTME: Validates partner capacity ceilings and the expected revision.
// ABOUTME: Retains manual construction by the capacity-policy handler.

using FluentValidation;

namespace Event.ControlPlane.Application.Features.Partners;

internal sealed class UpdateControlPlaneCapacityPolicyCommandValidator
    : AbstractValidator<UpdateControlPlaneCapacityPolicyCommand>
{
    public UpdateControlPlaneCapacityPolicyCommandValidator()
    {
        RuleFor(request => request.ExpectedRevision).GreaterThan(0);
        RuleFor(request => request.MaximumActiveCustomers).InclusiveBetween(1, 10_000);
        RuleFor(request => request.MaximumManagedInstancesPerCustomer).InclusiveBetween(1, 1_000);
        RuleFor(request => request.MaximumActiveOperations).InclusiveBetween(1, 1_000);
        RuleFor(request => request.MaximumActiveOnboardingPerCustomer).InclusiveBetween(1, 1_000);
        RuleFor(request => request.MaximumProviderProfilesPerCustomer).InclusiveBetween(1, 1_000);
        RuleFor(request => request.MaximumActiveOperationsPerDeployment).InclusiveBetween(1, 20);
    }
}
