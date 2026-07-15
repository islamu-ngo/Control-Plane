// ABOUTME: Exposes HAL-gated provisioning operation reads and cancellation requests to human operators.
// ABOUTME: Keeps execution asynchronous and returns only bounded redacted operation evidence.

using System.Text.Json.Serialization;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.API.Support;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Features.Operations;
using Event.ControlPlane.Domain.Operations;
using Event.ControlPlane.Application.Features.Support;
using Microsoft.AspNetCore.Mvc;
using MediatR;

namespace Event.ControlPlane.API.Operations;

public static class ProvisioningOperationEndpointExtensions
{
    public static WebApplication MapProvisioningOperationEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/operations")
            .AddEndpointFilter<ControlPlaneHalAuthorizationFilter>()
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)
            .WithTags("Provisioning Operations");

        group.MapGet("/{operationId:guid}", async (
                Guid operationId,
                [FromHeader(Name = SupportGrantEndpointExtensions.HeaderName)] Guid? supportGrantId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                if (supportGrantId is { } grantId)
                {
                    var grantUse = await sender.Send(
                        new AuthorizeSupportGrantOperationReadCommand(grantId, operationId),
                        cancellationToken);
                    if (!grantUse.IsSuccess)
                    {
                        return grantUse.ToHttpResult(_ => TypedResults.NoContent());
                    }
                }

                var result = await sender.Send(
                    new GetProvisioningOperationQuery(operationId),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    ProvisioningOperationResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("GetProvisioningOperation")
            .WithSummary("Gets a partner-owned provisioning operation")
            .Produces<ProvisioningOperationResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/{operationId:guid}/cancel", async (
                Guid operationId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new RequestProvisioningOperationCancellationCommand(operationId),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Accepted(
                    $"/api/operations/{value.Id}",
                    ProvisioningOperationResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Cancel, HttpMethods.Post)
            .WithName("CancelProvisioningOperation")
            .WithSummary("Cancels an operation only while its operation-specific pre-effect policy permits")
            .Produces<ProvisioningOperationResource>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        return app;
    }
}

public sealed record ProvisioningOperationResource(
    Guid Id,
    Guid? DeploymentId,
    Guid? ManagedEventInstanceId,
    Guid? ClientOnboardingOrderId,
    ProvisioningOperationKind Kind,
    ProvisioningOperationStatus Status,
    long DesiredStateVersion,
    long? ApprovedRevision,
    string? SpecificationHash,
    string? DesiredStateHash,
    string? ObservedStateHash,
    string CurrentStep,
    OperationReconciliationStatus ReconciliationStatus,
    DateTimeOffset? NextAttemptAt,
    DateTimeOffset? CancellationRequestedAt,
    string? TerminalErrorCode,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<OperationAttemptView> Attempts,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static ProvisioningOperationResource From(ProvisioningOperationView operation)
    {
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new($"/api/operations/{operation.Id}", "GET")
        };
        if (operation.DeploymentId is { } deploymentId)
        {
            links["deployment"] = new($"/api/event-deployments/{deploymentId}", "GET");
        }

        if (operation.ManagedEventInstanceId is { } managedEventInstanceId)
        {
            links["managed-event-instance"] = new(
                $"/api/managed-event-instances/{managedEventInstanceId}",
                "GET");
        }
        if (operation.ClientOnboardingOrderId is { } onboardingOrderId)
        {
            links["client-onboarding-order"] = new(
                $"/api/client-onboarding/{onboardingOrderId}",
                "GET");
        }
        if (ManagedInstanceLifecycleOperationPolicy.CanRequestCancellation(operation))
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.Cancel,
                $"/api/operations/{operation.Id}/cancel",
                HttpMethods.Post,
                "provisioning_operation",
                resourceFacts: new CerbosResourceFacts(
                    operation.Id,
                    Status: operation.Status.ToString()));
        }

        return new(
            operation.Id,
            operation.DeploymentId,
            operation.ManagedEventInstanceId,
            operation.ClientOnboardingOrderId,
            operation.Kind,
            operation.Status,
            operation.DesiredStateVersion,
            operation.ApprovedRevision,
            operation.SpecificationHash,
            operation.DesiredStateHash,
            operation.ObservedStateHash,
            operation.CurrentStep,
            operation.ReconciliationStatus,
            operation.NextAttemptAt,
            operation.CancellationRequestedAt,
            operation.TerminalErrorCode,
            operation.CreatedAt,
            operation.UpdatedAt,
            operation.CompletedAt,
            operation.Attempts,
            links);
    }
}
