// ABOUTME: Defines a support grant projection with scope, lifecycle, and revocation metadata.
// ABOUTME: Computes revocability from the grant's active state at observation time.

using Event.ControlPlane.Domain.Support;

namespace Event.ControlPlane.Application.Features.Support;

public sealed record SupportGrantView(
    Guid Id,
    Guid PartnerAccountId,
    Guid CustomerAccountId,
    Guid ManagedEventInstanceId,
    string CreatedByActorId,
    string TicketReference,
    string Reason,
    SupportAccessMode AccessMode,
    IReadOnlyList<SupportGrantAction> Actions,
    SupportGrantStatus Status,
    bool CanRevoke,
    DateTimeOffset StartsAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset? RevokedAt,
    DateTimeOffset? ExpiredAt,
    string? RevokedByActorId,
    string? RevocationReason)
{
    internal static SupportGrantView From(SupportGrant grant, DateTimeOffset observedAt) =>
        new(
            grant.Id,
            grant.PartnerAccountId,
            grant.CustomerAccountId,
            grant.ManagedEventInstanceId,
            grant.ActorId,
            grant.TicketReference,
            grant.Reason,
            grant.AccessMode,
            grant.Actions,
            grant.Status,
            grant.IsActiveAt(observedAt),
            grant.StartsAt,
            grant.ExpiresAt,
            grant.CreatedAt,
            grant.RevokedAt,
            grant.ExpiredAt,
            grant.RevokedByActorId,
            grant.RevocationReason);
}
