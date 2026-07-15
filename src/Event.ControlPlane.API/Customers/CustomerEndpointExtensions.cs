// ABOUTME: Exposes authenticated customer create and partner-scoped customer read endpoints.
// ABOUTME: Rejects unknown request members and returns only secret-free HAL resources.

using System.Text.Json.Serialization;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Customers;
using Event.ControlPlane.Application.Features.Fleet;
using Event.ControlPlane.Domain.Accounts;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Event.ControlPlane.API.Customers;

public static class CustomerEndpointExtensions
{
    public static WebApplication MapCustomerEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/customers")
            .AddEndpointFilter<ControlPlaneHalAuthorizationFilter>()
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)
            .WithTags("Customers");

        group.MapGet("", async (
                int? pageNumber,
                int? pageSize,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new ListCustomerAccountsQuery(
                        pageNumber ?? PageRequest.DefaultPageNumber,
                        pageSize ?? PageRequest.DefaultPageSize),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    ControlPlanePagedResource<CustomerAccountResource>.From(
                        value.Page,
                        CustomerAccountResource.From,
                        CollectionLinks(value.CanCreate))));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("ListCustomerAccounts")
            .WithSummary("Lists customer accounts owned by the active partner")
            .Produces<ControlPlanePagedResource<CustomerAccountResource>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("", async (
                CreateCustomerAccountRequest request,
                [FromHeader(Name = "Idempotency-Key")] string idempotencyKey,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new CreateCustomerAccountCommand(
                        request.DisplayName,
                        request.ExternalReference,
                        request.CommercialAttributionReference,
                        idempotencyKey),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Created(
                    $"/api/customers/{value.Id}",
                    CustomerAccountResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Create, HttpMethods.Post)
            .WithName("CreateCustomerAccount")
            .WithSummary("Creates a customer account for the active partner")
            .Produces<CustomerAccountResource>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPut("/{customerAccountId:guid}", async (
                Guid customerAccountId,
                UpdateCustomerAccountRequest request,
                [FromHeader(Name = "Idempotency-Key")] string idempotencyKey,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new UpdateCustomerAccountCommand(
                        customerAccountId,
                        request.ExpectedRevision,
                        request.DisplayName,
                        request.ExternalReference,
                        request.CommercialAttributionReference,
                        idempotencyKey),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(CustomerAccountResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Update, HttpMethods.Put)
            .WithName("UpdateCustomerAccount")
            .WithSummary("Updates bounded customer attribution metadata")
            .Produces<CustomerAccountResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/{customerAccountId:guid}/archive", async (
                Guid customerAccountId,
                CustomerLifecycleRequest request,
                [FromHeader(Name = "Idempotency-Key")] string idempotencyKey,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new ArchiveCustomerAccountCommand(
                        customerAccountId,
                        request.ExpectedRevision,
                        idempotencyKey),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(CustomerAccountResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Archive, HttpMethods.Post)
            .WithName("ArchiveCustomerAccount")
            .WithSummary("Archives a customer without deleting retained evidence")
            .Produces<CustomerAccountResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/{customerAccountId:guid}/restore", async (
                Guid customerAccountId,
                CustomerLifecycleRequest request,
                [FromHeader(Name = "Idempotency-Key")] string idempotencyKey,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new RestoreCustomerAccountCommand(
                        customerAccountId,
                        request.ExpectedRevision,
                        idempotencyKey),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(CustomerAccountResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Restore, HttpMethods.Post)
            .WithName("RestoreCustomerAccount")
            .WithSummary("Restores an archived customer after capacity revalidation")
            .Produces<CustomerAccountResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapGet("/{customerAccountId:guid}", async (
                Guid customerAccountId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new GetCustomerAccountQuery(customerAccountId),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    CustomerAccountResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("GetCustomerAccount")
            .WithSummary("Gets a customer account owned by the active partner")
            .Produces<CustomerAccountResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapGet("/{customerAccountId:guid}/summary", async (
                Guid customerAccountId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new GetCustomerOperationsSummaryQuery(customerAccountId),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    CustomerOperationsSummaryResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("GetCustomerOperationsSummary")
            .WithSummary("Gets bounded customer-attributed fleet operations and evidence")
            .Produces<CustomerOperationsSummaryResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        return app;
    }

    private static IReadOnlyDictionary<string, ControlPlaneHalLink> CollectionLinks(bool canCreate)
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
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreateCustomerAccountRequest
{
    public required string DisplayName { get; init; }
    public string? ExternalReference { get; init; }
    public string? CommercialAttributionReference { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateCustomerAccountRequest
{
    public required long ExpectedRevision { get; init; }
    public required string DisplayName { get; init; }
    public string? ExternalReference { get; init; }
    public string? CommercialAttributionReference { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CustomerLifecycleRequest
{
    public required long ExpectedRevision { get; init; }
}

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
