// ABOUTME: Validates operational evidence export bounds and optional resource filters.
// ABOUTME: Retains manual construction by the evidence query handler.

using FluentValidation;

namespace Event.ControlPlane.Application.Features.Evidence;

internal sealed class ExportOperationalEvidenceQueryValidator
    : AbstractValidator<ExportOperationalEvidenceQuery>
{
    public ExportOperationalEvidenceQueryValidator()
    {
        RuleFor(request => request.From).LessThanOrEqualTo(request => request.To);
        RuleFor(request => request.To - request.From).LessThanOrEqualTo(TimeSpan.FromDays(366));
        RuleFor(request => request.CustomerAccountId)
            .Must(value => value is null || value.Value.Version == 7);
        RuleFor(request => request.DeploymentId)
            .Must(value => value is null || value.Value.Version == 7);
        RuleFor(request => request.ResourceType).MaximumLength(100);
        RuleFor(request => request.ResourceId).MaximumLength(200);
        RuleFor(request => request.MaximumCount).InclusiveBetween(1, 1_000);
    }
}
