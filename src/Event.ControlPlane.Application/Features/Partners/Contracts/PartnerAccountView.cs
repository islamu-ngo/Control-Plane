// ABOUTME: Defines the partner account projection returned by partner use cases.
// ABOUTME: Maps partner status, revision, and capacity policy without exposing persistence.

using Event.ControlPlane.Domain.Accounts;

namespace Event.ControlPlane.Application.Features.Partners;

public sealed record PartnerAccountView(
    Guid Id,
    string DisplayName,
    AccountStatus Status,
    long Revision,
    ControlPlaneCapacityPolicy CapacityPolicy,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    internal static PartnerAccountView From(PartnerAccount partner) =>
        new(
            partner.Id,
            partner.DisplayName,
            partner.Status,
            partner.Revision,
            partner.CapacityPolicy,
            partner.CreatedAt,
            partner.UpdatedAt);
}
