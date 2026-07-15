// ABOUTME: Defines an immutable customer provisioning profile revision projection.
// ABOUTME: Maps revision identity, hash, lifecycle, and audit actors unchanged.

using Event.ControlPlane.Domain.Onboarding;

namespace Event.ControlPlane.Application.Features.Customers;

public sealed record CustomerProvisioningProfileRevisionView(
    Guid Id,
    Guid PartnerAccountId,
    Guid CustomerAccountId,
    long Revision,
    Guid? BasedOnRevisionId,
    CustomerProvisioningProfile Profile,
    string ProfileHash,
    CustomerProvisioningProfileRevisionStatus Status,
    string CreatedByActorId,
    DateTimeOffset CreatedAt,
    string? ApprovedByActorId,
    DateTimeOffset? ApprovedAt)
{
    internal static CustomerProvisioningProfileRevisionView From(
        CustomerProvisioningProfileRevision revision) =>
        new(
            revision.Id,
            revision.PartnerAccountId,
            revision.CustomerAccountId,
            revision.Revision,
            revision.BasedOnRevisionId,
            revision.Profile,
            revision.ProfileHash,
            revision.Status,
            revision.CreatedByActorId,
            revision.CreatedAt,
            revision.ApprovedByActorId,
            revision.ApprovedAt);
}
