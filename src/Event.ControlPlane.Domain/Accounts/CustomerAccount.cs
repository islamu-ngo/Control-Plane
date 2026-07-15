// ABOUTME: Models a customer account owned by one local Control Plane partner.
// ABOUTME: Preserves minimal external and commercial attribution without importing Event users.

using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Accounts;

public sealed class CustomerAccount
{
    private CustomerAccount(
        Guid id,
        Guid partnerAccountId,
        string displayName,
        string? externalReference,
        string? commercialAttributionReference,
        DateTimeOffset createdAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        PartnerAccountId = DomainIdentity.RequireVersion7(partnerAccountId, nameof(partnerAccountId));
        DisplayName = DomainGuard.Required(displayName, 200, nameof(displayName));
        ExternalReference = DomainGuard.Optional(externalReference, 100, nameof(externalReference));
        CommercialAttributionReference = DomainGuard.Optional(
            commercialAttributionReference,
            100,
            nameof(commercialAttributionReference));
        CreatedAt = UtcTime.Require(createdAt, nameof(createdAt));
        UpdatedAt = CreatedAt;
        Status = AccountStatus.Active;
        Revision = 1;
    }

    public Guid Id { get; }
    public Guid PartnerAccountId { get; }
    public string DisplayName { get; private set; }
    public string? ExternalReference { get; private set; }
    public string? CommercialAttributionReference { get; private set; }
    public AccountStatus Status { get; private set; }
    public long Revision { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static CustomerAccount Create(
        Guid id,
        Guid partnerAccountId,
        string displayName,
        string? externalReference,
        string? commercialAttributionReference,
        DateTimeOffset createdAt) =>
        new(
            id,
            partnerAccountId,
            displayName,
            externalReference,
            commercialAttributionReference,
            createdAt);

    public void Update(
        string displayName,
        string? externalReference,
        string? commercialAttributionReference,
        DateTimeOffset changedAt)
    {
        UtcTime.RequireNotBefore(changedAt, UpdatedAt, nameof(changedAt));
        DisplayName = DomainGuard.Required(displayName, 200, nameof(displayName));
        ExternalReference = DomainGuard.Optional(externalReference, 100, nameof(externalReference));
        CommercialAttributionReference = DomainGuard.Optional(
            commercialAttributionReference,
            100,
            nameof(commercialAttributionReference));
        Revision = checked(Revision + 1);
        UpdatedAt = changedAt;
    }

    public void SetStatus(AccountStatus status, DateTimeOffset changedAt)
    {
        UtcTime.RequireNotBefore(changedAt, UpdatedAt, nameof(changedAt));
        Status = status;
        Revision = checked(Revision + 1);
        UpdatedAt = changedAt;
    }
}
