// ABOUTME: Exposes the strict partner-machine client onboarding and customer bootstrap HTTP contract.
// ABOUTME: Returns RFC7807 failures, asynchronous HAL resources, and no provider or Event credentials.

using System.Text.Json.Serialization;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Customers;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Customers;
using Event.ControlPlane.Application.Features.Onboarding;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Operations;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Event.ControlPlane.API.Onboarding;

public static class ClientOnboardingEndpointExtensions
{
    public static WebApplication MapClientOnboardingEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/client-onboarding")
            .AddEndpointFilter<ControlPlaneHalAuthorizationFilter>()
            .WithTags("Client Onboarding");

        group.MapPost("/preview", async (
                ClientOnboardingRequest request,
                [FromHeader(Name = "Idempotency-Key")] string idempotencyKey,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new PreviewClientOnboardingCommand(request.ToInput(), idempotencyKey),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    ClientOnboardingPreviewResource.From(value)));
            })
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Preview, HttpMethods.Post)
            .WithName("PreviewClientOnboarding")
            .WithSummary("Previews an exact partner-owned client onboarding request")
            .Produces<ClientOnboardingPreviewResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("", async (
                ClientOnboardingRequest request,
                [FromHeader(Name = "Idempotency-Key")] string idempotencyKey,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new CreateClientOnboardingCommand(request.ToInput(), idempotencyKey),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Accepted(
                    ClientOnboardingOrderResource.StatusPath(value.Id),
                    ClientOnboardingOrderResource.From(value)));
            })
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Create, HttpMethods.Post)
            .WithName("CreateClientOnboarding")
            .WithSummary("Creates a durable partner-owned client onboarding order")
            .Produces<ClientOnboardingOrderResource>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapGet("/{onboardingOrderId:guid}", async (
                Guid onboardingOrderId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new GetClientOnboardingOrderQuery(onboardingOrderId),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    ClientOnboardingOrderResource.From(value)));
            })
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingReadPolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("GetClientOnboarding")
            .WithSummary("Gets one partner-owned client onboarding order")
            .Produces<ClientOnboardingOrderResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapGet("/{onboardingOrderId:guid}/events", async (
                Guid onboardingOrderId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new GetClientOnboardingEventsQuery(onboardingOrderId),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    ClientOnboardingEventCollectionResource.From(value)));
            })
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingReadPolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("GetClientOnboardingEvents")
            .WithSummary("Gets the bounded immutable onboarding order timeline")
            .Produces<ClientOnboardingEventCollectionResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapGet("/{onboardingOrderId:guid}/operation", async (
                Guid onboardingOrderId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new GetClientOnboardingOperationQuery(onboardingOrderId),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    ClientOnboardingOperationResource.From(value)));
            })
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingReadPolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("GetClientOnboardingOperation")
            .WithSummary("Gets the current operation for one partner-owned onboarding order")
            .Produces<ClientOnboardingOperationResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        MapWrite(
            group,
            "/{onboardingOrderId:guid}/approve",
            ControlPlaneMutationRelations.Approve,
            "ApproveClientOnboarding",
            "Approves an exact client onboarding order",
            ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy,
            static (id, key) => new ApproveClientOnboardingCommand(id, key));
        MapWrite(
            group,
            "/{onboardingOrderId:guid}/execute",
            ControlPlaneMutationRelations.Execute,
            "ExecuteClientOnboarding",
            "Schedules an approved client onboarding order",
            ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy,
            static (id, key) => new ExecuteClientOnboardingCommand(id, key));
        MapWrite(
            group,
            "/{onboardingOrderId:guid}/cancel",
            ControlPlaneMutationRelations.Cancel,
            "CancelClientOnboarding",
            "Cancels a client onboarding order before execution",
            ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCancelPolicy,
            static (id, key) => new CancelClientOnboardingCommand(id, key));
        MapWrite(
            group,
            "/{onboardingOrderId:guid}/retry",
            ControlPlaneMutationRelations.Retry,
            "RetryClientOnboarding",
            "Schedules a failed client onboarding order again",
            ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingCreatePolicy,
            static (id, key) => new RetryClientOnboardingCommand(id, key));

        app.MapGet("/api/managed-tenant-bindings/{bindingId:guid}", async (
                Guid bindingId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new GetManagedTenantBindingQuery(bindingId),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    ManagedTenantBindingResource.From(value)));
            })
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.PartnerOnboardingReadPolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithTags("Managed Tenant Bindings")
            .WithName("GetManagedTenantBinding")
            .WithSummary("Gets one reference-only Event managed tenant binding")
            .Produces<ManagedTenantBindingResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        return app;
    }

    public static WebApplication MapPartnerCustomerEndpoints(this WebApplication app)
    {
        app.MapPost("/api/partner-customers", async (
                CreatePartnerCustomerAccountRequest request,
                [FromHeader(Name = "Idempotency-Key")] string idempotencyKey,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new CreatePartnerCustomerAccountCommand(
                        request.DisplayName,
                        request.ExternalReference,
                        request.CommercialAttributionReference,
                        idempotencyKey),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Created(
                    $"/api/customers/{value.Id}",
                    PartnerCustomerAccountResource.From(value)));
            })
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.PartnerCustomersCreatePolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Create, HttpMethods.Post)
            .WithTags("Partner Customers")
            .WithName("CreatePartnerCustomerAccount")
            .WithSummary("Creates a customer for the bound partner automation client")
            .Produces<PartnerCustomerAccountResource>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        return app;
    }

    private static void MapWrite<TCommand>(
        RouteGroupBuilder group,
        string pattern,
        string relation,
        string name,
        string summary,
        string policy,
        Func<Guid, string, TCommand> createCommand)
        where TCommand : IRequest<CommandResult<ClientOnboardingOrderView>>
    {
        group.MapPost(pattern, async (
                Guid onboardingOrderId,
                [FromHeader(Name = "Idempotency-Key")] string idempotencyKey,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    createCommand(onboardingOrderId, idempotencyKey),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Accepted(
                    ClientOnboardingOrderResource.StatusPath(value.Id),
                    ClientOnboardingOrderResource.From(value)));
            })
            .RequireAuthorization(policy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(relation, HttpMethods.Post)
            .WithName(name)
            .WithSummary(summary)
            .Produces<ClientOnboardingOrderResource>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ClientOnboardingRequest
{
    public required Guid CustomerAccountId { get; init; }
    public required string ExternalSource { get; init; }
    public required string ExternalReference { get; init; }
    public required long ProfileRevision { get; init; }
    public required string ExpectedProfileHash { get; init; }
    public required ClientFulfillmentMode FulfillmentMode { get; init; }
    public EventDeploymentMode EventDeploymentMode { get; init; } = EventDeploymentMode.SingleTenant;
    public required InfrastructurePlacement? InfrastructurePlacement { get; init; }
    public required Guid? TargetManagedInstanceId { get; init; }
    public ClientTenantProvisioningRequest? Tenant { get; init; }
    public Guid? PreviewId { get; init; }
    public string? ExpectedPreviewHash { get; init; }
    public Guid? DedicatedDeploymentId { get; init; }

    public ClientOnboardingRequestInput ToInput() =>
        new(
            CustomerAccountId,
            ExternalSource,
            ExternalReference,
            ProfileRevision,
            ExpectedProfileHash,
            FulfillmentMode,
            EventDeploymentMode,
            InfrastructurePlacement,
            TargetManagedInstanceId,
            Tenant?.ToInput(),
            PreviewId,
            ExpectedPreviewHash,
            DedicatedDeploymentId);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ClientTenantProvisioningRequest
{
    public required string TenantName { get; init; }
    public required string TenantSlug { get; init; }
    public required ClientTenantAdministratorRequest? Administrator { get; init; }

    public ClientTenantProvisioningInput ToInput() =>
        new(TenantName, TenantSlug, Administrator?.ToInput());
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ClientTenantAdministratorRequest
{
    public ClientTenantExternalIdentityRequest? ExternalIdentity { get; init; }
    public ClientTenantAdministratorInvitationRequest? Invitation { get; init; }

    public EventTenantAdministrator ToInput() =>
        new(ExternalIdentity?.ToInput(), Invitation?.ToInput());
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ClientTenantExternalIdentityRequest
{
    public required string IdentityProvider { get; init; }
    public required string Subject { get; init; }
    public required string Email { get; init; }
    public required string FirstName { get; init; }
    public required string LastName { get; init; }
    public string? DisplayName { get; init; }
    public bool EmailVerified { get; init; }

    public EventTenantExternalIdentity ToInput() =>
        new(IdentityProvider, Subject, Email, FirstName, LastName, DisplayName, EmailVerified);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ClientTenantAdministratorInvitationRequest
{
    public required string Email { get; init; }
    public required string FirstName { get; init; }
    public required string LastName { get; init; }
    public string? DisplayName { get; init; }

    public EventTenantAdministratorInvitation ToInput() =>
        new(Email, FirstName, LastName, DisplayName);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreatePartnerCustomerAccountRequest
{
    public required string DisplayName { get; init; }
    public string? ExternalReference { get; init; }
    public string? CommercialAttributionReference { get; init; }
}

public sealed record ClientOnboardingPreviewResource(
    Guid? PreviewId,
    Guid CustomerAccountId,
    Guid ProfileRevisionId,
    long ProfileRevision,
    string ProfileHash,
    ClientFulfillmentMode FulfillmentMode,
    EventDeploymentMode EventDeploymentMode,
    InfrastructurePlacement? InfrastructurePlacement,
    Guid? TargetManagedInstanceId,
    string RequestHash,
    string? EventNormalizedRequestHash,
    string? PreflightHash,
    string? PolicyEvidenceHash,
    string? PreviewHash,
    string? EventVersion,
    string? ManagementApiVersion,
    Guid? EventInstanceId,
    EventTenantProvisioningCapacity? Capacity,
    DateTimeOffset? AssessedAt,
    DateTimeOffset? ExpiresAt,
    bool CanCreate,
    string CorrelationId,
    Guid? DedicatedDeploymentId,
    Guid? DedicatedDeploymentRevisionId,
    long? DedicatedDeploymentRevision,
    string? DeploymentSpecificationHash,
    string? DeploymentPreviewHash,
    Guid? InfrastructureConnectionId,
    string? CapabilityEvidenceHash,
    string? TargetServerUuid,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static ClientOnboardingPreviewResource From(ClientOnboardingPreviewView preview) =>
        new(
            preview.PreviewId,
            preview.CustomerAccountId,
            preview.ProfileRevisionId,
            preview.ProfileRevision,
            preview.ProfileHash,
            preview.FulfillmentMode,
            preview.EventDeploymentMode,
            preview.InfrastructurePlacement,
            preview.TargetManagedInstanceId,
            preview.RequestHash,
            preview.EventNormalizedRequestHash,
            preview.PreflightHash,
            preview.PolicyEvidenceHash,
            preview.PreviewHash,
            preview.EventVersion,
            preview.ManagementApiVersion,
            preview.EventInstanceId,
            preview.Capacity,
            preview.AssessedAt,
            preview.ExpiresAt,
            preview.CanCreate,
            preview.CorrelationId,
            preview.DedicatedDeploymentId,
            preview.DedicatedDeploymentRevisionId,
            preview.DedicatedDeploymentRevision,
            preview.DeploymentSpecificationHash,
            preview.DeploymentPreviewHash,
            preview.InfrastructureConnectionId,
            preview.CapabilityEvidenceHash,
            preview.TargetServerUuid,
            BuildLinks(preview));

    private static IReadOnlyDictionary<string, ControlPlaneHalLink> BuildLinks(
        ClientOnboardingPreviewView preview)
    {
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal);
        if (preview.CanCreate)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.Create,
                "/api/client-onboarding",
                HttpMethods.Post,
                "client_onboarding_order",
                resourceFacts: new CerbosResourceFacts(CustomerAccountId: preview.CustomerAccountId));
        }

        return links;
    }
}

public sealed record ClientOnboardingOrderResource(
    Guid Id,
    Guid CustomerAccountId,
    string ExternalSource,
    string ExternalReference,
    Guid ProfileRevisionId,
    long ProfileRevision,
    string ProfileHash,
    Guid? PreviewId,
    string? PreflightHash,
    string? PreviewHash,
    string? ExecutionPreflightHash,
    ClientFulfillmentMode FulfillmentMode,
    Guid? TargetManagedInstanceId,
    ClientOnboardingOrderState State,
    Guid? CurrentOperationId,
    Guid? ResultManagedInstanceId,
    Guid? ResultManagedTenantBindingId,
    Guid? EventTenantProvisioningOperationId,
    Guid? DedicatedDeploymentId,
    Guid? DedicatedDeploymentRevisionId,
    long? DedicatedDeploymentRevision,
    string? DeploymentSpecificationHash,
    string? DeploymentPreviewHash,
    Guid? PreparedManagedInstanceId,
    Guid? EventDeploymentProvisioningOperationId,
    Uri? InstanceAdministrationEntryUrl,
    string RequestHash,
    string StatusUrl,
    string EventsUrl,
    string? OperationStatusUrl,
    IReadOnlyList<string> SafeNextActions,
    string CorrelationId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ApprovedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? FailedAt,
    DateTimeOffset? CancelledAt,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static string StatusPath(Guid id) => $"/api/client-onboarding/{id}";

    public static ClientOnboardingOrderResource From(ClientOnboardingOrderView order)
    {
        var statusUrl = StatusPath(order.Id);
        var eventsUrl = $"{statusUrl}/events";
        var links = BuildLinks(order, statusUrl, eventsUrl);
        var safeNextActions = links.Keys
            .Where(key => key is "approve" or "execute" or "cancel" or "retry")
            .Order(StringComparer.Ordinal)
            .ToArray();
        return new(
            order.Id,
            order.CustomerAccountId,
            order.ExternalSource,
            order.ExternalReference,
            order.ProfileRevisionId,
            order.ProfileRevision,
            order.ProfileHash,
            order.PreviewId,
            order.PreflightHash,
            order.PreviewHash,
            order.ExecutionPreflightHash,
            order.FulfillmentMode,
            order.TargetManagedInstanceId,
            order.State,
            order.CurrentOperationId,
            order.ResultManagedInstanceId,
            order.ResultManagedTenantBindingId,
            order.EventTenantProvisioningOperationId,
            order.DedicatedDeploymentId,
            order.DedicatedDeploymentRevisionId,
            order.DedicatedDeploymentRevision,
            order.DeploymentSpecificationHash,
            order.DeploymentPreviewHash,
            order.PreparedManagedInstanceId,
            order.EventDeploymentProvisioningOperationId,
            order.InstanceAdministrationEntryUrl,
            order.RequestHash,
            statusUrl,
            eventsUrl,
            order.CurrentOperationId is null ? null : $"{statusUrl}/operation",
            safeNextActions,
            order.CorrelationId,
            order.CreatedAt,
            order.UpdatedAt,
            order.ApprovedAt,
            order.CompletedAt,
            order.FailedAt,
            order.CancelledAt,
            links);
    }

    private static IReadOnlyDictionary<string, ControlPlaneHalLink> BuildLinks(
        ClientOnboardingOrderView order,
        string statusUrl,
        string eventsUrl)
    {
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal);
        if (order.CanRead)
        {
            links["self"] = new(statusUrl, "GET");
            links["events"] = new(eventsUrl, "GET");
            if (order.CurrentOperationId is not null)
            {
                links["operation-status"] = new($"{statusUrl}/operation", "GET");
            }

            if (order.ResultManagedTenantBindingId is { } bindingId)
            {
                links["tenant-binding"] = new($"/api/managed-tenant-bindings/{bindingId:D}", "GET");
            }

            if (order.ResultManagedInstanceId is { } managedInstanceId)
            {
                links["managed-instance"] = new($"/api/managed-event-instances/{managedInstanceId:D}", "GET");
            }

            if (order.InstanceAdministrationEntryUrl is { } instanceAdministrationEntryUrl)
            {
                links["event-instance-admin-entry"] = new(instanceAdministrationEntryUrl.AbsoluteUri, "GET");
            }
        }

        if (order.CanApprove)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.Approve,
                $"{statusUrl}/approve",
                HttpMethods.Post,
                "client_onboarding_order",
                resourceFacts: OrderFacts(order));
        }

        if (order.CanExecute)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.Execute,
                $"{statusUrl}/execute",
                HttpMethods.Post,
                "client_onboarding_order",
                resourceFacts: OrderFacts(order));
        }

        if (order.CanCancel)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.Cancel,
                $"{statusUrl}/cancel",
                HttpMethods.Post,
                "client_onboarding_order",
                resourceFacts: OrderFacts(order));
        }

        if (order.CanRetry)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.Retry,
                $"{statusUrl}/retry",
                HttpMethods.Post,
                "client_onboarding_order",
                resourceFacts: OrderFacts(order));
        }

        return links;
    }

    private static CerbosResourceFacts OrderFacts(ClientOnboardingOrderView order) =>
        new(
            order.Id,
            CustomerAccountId: order.CustomerAccountId,
            Status: order.State.ToString());
}

public sealed record ClientOnboardingOperationAttemptResource(
    Guid Id,
    int Number,
    string Step,
    OperationAttemptStatus Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    string? ErrorCode)
{
    public static ClientOnboardingOperationAttemptResource From(
        ClientOnboardingOperationAttemptView attempt) =>
        new(
            attempt.Id,
            attempt.Number,
            attempt.Step,
            attempt.Status,
            attempt.StartedAt,
            attempt.CompletedAt,
            attempt.ErrorCode);
}

public sealed record ClientOnboardingOperationResource(
    Guid Id,
    Guid OnboardingOrderId,
    ProvisioningOperationStatus Status,
    OperationReconciliationStatus ReconciliationStatus,
    string CurrentStep,
    DateTimeOffset? NextAttemptAt,
    DateTimeOffset? CancellationRequestedAt,
    string? TerminalErrorCode,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<ClientOnboardingOperationAttemptResource> Attempts,
    string CorrelationId,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static ClientOnboardingOperationResource From(ClientOnboardingOperationView operation)
    {
        var orderUrl = ClientOnboardingOrderResource.StatusPath(operation.OnboardingOrderId);
        return new(
            operation.Id,
            operation.OnboardingOrderId,
            operation.Status,
            operation.ReconciliationStatus,
            operation.CurrentStep,
            operation.NextAttemptAt,
            operation.CancellationRequestedAt,
            operation.TerminalErrorCode,
            operation.CreatedAt,
            operation.UpdatedAt,
            operation.CompletedAt,
            operation.Attempts.Select(ClientOnboardingOperationAttemptResource.From).ToArray(),
            operation.CorrelationId,
            new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
            {
                ["self"] = new($"{orderUrl}/operation", "GET"),
                ["order"] = new(orderUrl, "GET"),
                ["events"] = new($"{orderUrl}/events", "GET")
            });
    }
}

public sealed record ClientOnboardingOrderEventResource(
    Guid Id,
    ClientOnboardingOrderEventKind Kind,
    ClientOnboardingOrderState State,
    string CorrelationId,
    Guid? OperationId,
    string? Code,
    DateTimeOffset OccurredAt)
{
    public static ClientOnboardingOrderEventResource From(ClientOnboardingOrderEventView orderEvent) =>
        new(
            orderEvent.Id,
            orderEvent.Kind,
            orderEvent.State,
            orderEvent.CorrelationId,
            orderEvent.OperationId,
            orderEvent.Code,
            orderEvent.OccurredAt);
}

public sealed record ClientOnboardingEventCollectionResource(
    Guid OnboardingOrderId,
    IReadOnlyList<ClientOnboardingOrderEventResource> Events,
    string CorrelationId,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static ClientOnboardingEventCollectionResource From(
        ClientOnboardingEventCollectionView collection)
    {
        var statusUrl = ClientOnboardingOrderResource.StatusPath(collection.OnboardingOrderId);
        return new(
            collection.OnboardingOrderId,
            collection.Events.Select(ClientOnboardingOrderEventResource.From).ToArray(),
            collection.CorrelationId,
            new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
            {
                ["self"] = new($"{statusUrl}/events", "GET"),
                ["order"] = new(statusUrl, "GET")
            });
    }
}

public sealed record ManagedTenantBindingResource(
    Guid Id,
    Guid CustomerAccountId,
    Guid ManagedEventInstanceId,
    Guid EventTenantId,
    string TenantSlug,
    Guid ProvisioningOperationId,
    Guid OnboardingOrderId,
    ManagedTenantBindingStatus Status,
    Uri InstanceAdministrationEntryUrl,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastObservedAt,
    string CorrelationId,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static ManagedTenantBindingResource From(ManagedTenantBindingView binding) =>
        new(
            binding.Id,
            binding.CustomerAccountId,
            binding.ManagedEventInstanceId,
            binding.EventTenantId,
            binding.TenantSlug,
            binding.ProvisioningOperationId,
            binding.OnboardingOrderId,
            binding.Status,
            binding.InstanceAdministrationEntryUrl,
            binding.CreatedAt,
            binding.LastObservedAt,
            binding.CorrelationId,
            new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
            {
                ["self"] = new($"/api/managed-tenant-bindings/{binding.Id:D}", "GET"),
                ["order"] = new(ClientOnboardingOrderResource.StatusPath(binding.OnboardingOrderId), "GET"),
                ["event-instance-admin-entry"] = new(
                    binding.InstanceAdministrationEntryUrl.AbsoluteUri,
                    "GET")
            });
}

public sealed record PartnerCustomerAccountResource(
    Guid Id,
    string DisplayName,
    string? ExternalReference,
    string? CommercialAttributionReference,
    AccountStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static PartnerCustomerAccountResource From(CustomerAccountView customer) =>
        new(
            customer.Id,
            customer.DisplayName,
            customer.ExternalReference,
            customer.CommercialAttributionReference,
            customer.Status,
            customer.CreatedAt,
            customer.UpdatedAt,
            new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal));
}
