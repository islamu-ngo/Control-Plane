// ABOUTME: Defines the secret-free customer account projection returned by customer use cases.
// ABOUTME: Maps the customer aggregate without changing its public application contract.

using Event.ControlPlane.Domain.Accounts;

namespace Event.ControlPlane.Application.Features.Customers;

public sealed record CustomerAccountView(
    Guid Id,
    Guid PartnerAccountId,
    string DisplayName,
    string? ExternalReference,
    string? CommercialAttributionReference,
    AccountStatus Status,
    long Revision,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    internal static CustomerAccountView From(CustomerAccount customer) =>
        new(
            customer.Id,
            customer.PartnerAccountId,
            customer.DisplayName,
            customer.ExternalReference,
            customer.CommercialAttributionReference,
            customer.Status,
            customer.Revision,
            customer.CreatedAt,
            customer.UpdatedAt);
}
