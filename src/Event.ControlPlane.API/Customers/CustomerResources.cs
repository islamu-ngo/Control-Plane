// ABOUTME: Shapes customer account and operations-summary HAL resources.
// ABOUTME: Emits lifecycle mutation candidates from customer state for centralized authorization.

using System.Text.Json.Serialization;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Features.Customers;
using Event.ControlPlane.Application.Features.Fleet;
using Event.ControlPlane.Domain.Accounts;

namespace Event.ControlPlane.API.Customers;

public sealed record CustomerAccountResource(
    Guid Id,
    Guid PartnerAccountId,
    string DisplayName,
    string? ExternalReference,
    string? CommercialAttributionReference,
    AccountStatus Status,
    long Revision,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static CustomerAccountResource From(CustomerAccountView customer) =>
        new(
            customer.Id,
            customer.PartnerAccountId,
            customer.DisplayName,
            customer.ExternalReference,
            customer.CommercialAttributionReference,
            customer.Status,
            customer.Revision,
            customer.CreatedAt,
            customer.UpdatedAt,
            BuildLinks(customer));

    internal static IReadOnlyDictionary<string, ControlPlaneHalLink> CollectionLinks(bool canCreate)
    {
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new("/api/customers", "GET")
        };
        if (canCreate)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.Create,
                "/api/customers",
                HttpMethods.Post,
                "customer_account");
        }

        return links;
    }

    private static IReadOnlyDictionary<string, ControlPlaneHalLink> BuildLinks(CustomerAccountView customer)
    {
        var root = $"/api/customers/{customer.Id}";
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new(root, "GET"),
            ["summary"] = new($"{root}/summary", "GET"),
            ["provisioning-profiles"] = new($"{root}/provisioning-profiles", "GET")
        };
        if (customer.Status == AccountStatus.Active)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.Update,
                root,
                HttpMethods.Put,
                "customer_account",
                resourceFacts: new CerbosResourceFacts(
                    PartnerAccountId: customer.PartnerAccountId,
                    CustomerAccountId: customer.Id,
                    Status: customer.Status.ToString()));
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.Archive,
                $"{root}/archive",
                HttpMethods.Post,
                "customer_account",
                resourceFacts: new CerbosResourceFacts(
                    PartnerAccountId: customer.PartnerAccountId,
                    CustomerAccountId: customer.Id,
                    Status: customer.Status.ToString()));
        }
        else
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.Restore,
                $"{root}/restore",
                HttpMethods.Post,
                "customer_account",
                resourceFacts: new CerbosResourceFacts(
                    PartnerAccountId: customer.PartnerAccountId,
                    CustomerAccountId: customer.Id,
                    Status: customer.Status.ToString()));
        }

        return links;
    }
}

public sealed record CustomerOperationsSummaryResource(
    CustomerOperationsSummaryView Summary,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static CustomerOperationsSummaryResource From(CustomerOperationsSummaryView view) =>
        new(
            view,
            new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
            {
                ["self"] = new($"/api/customers/{view.Customer.Id}/summary", "GET"),
                ["customer"] = new($"/api/customers/{view.Customer.Id}", "GET"),
                ["fleet"] = new("/api/fleet", "GET")
            });
}
