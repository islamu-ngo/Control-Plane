// ABOUTME: Exposes partner-scoped existing-instance adoption and verified Coolify resource binding endpoints.
// ABOUTME: Returns HAL affordances for available product actions without exposing raw provider mutation APIs.

using System.Text.Json.Serialization;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.OpenApi;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.API.Support;
using Event.ControlPlane.API.Operations;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Features.Operations;
using Event.ControlPlane.Application.Features.Support;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Support;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Event.ControlPlane.API.ManagedInstances;

public static class ManagedEventInstanceEndpointExtensions
{
    public const string RegistrationChallengeHeader = "X-Registration-Challenge";

    public static WebApplication MapManagedEventInstanceEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/managed-event-instances")
            .AddEndpointFilter<ControlPlaneHalAuthorizationFilter>()
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.HumanOperatorPolicy)
            .WithTags("Managed Event Instances");

        group.MapGet("", async (
                int? pageNumber,
                int? pageSize,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new ListManagedEventInstancesQuery(
                        pageNumber ?? PageRequest.DefaultPageNumber,
                        pageSize ?? PageRequest.DefaultPageSize),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    ControlPlanePagedResource<ManagedEventInstanceSummaryResource>.From(
                        value,
                        ManagedEventInstanceSummaryResource.From,
                        CollectionLinks())));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("ListManagedEventInstances")
            .WithSummary("Lists managed Event instances owned by the active partner")
            .Produces<ControlPlanePagedResource<ManagedEventInstanceSummaryResource>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/adopt", async (
                AdoptExistingEventInstanceRequest request,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new AdoptExistingEventInstanceCommand(
                        request.CustomerAccountId,
                        request.DisplayName,
                        request.EventDeploymentMode,
                        request.Environment,
                        request.PublicEndpoint),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Created(
                    $"/api/managed-event-instances/{value.Id}",
                    ManagedEventInstanceResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Adopt, HttpMethods.Post)
            .WithName("AdoptExistingEventInstance")
            .WithSummary("Adopts an existing SingleTenant Event instance without provisioning infrastructure")
            .Produces<ManagedEventInstanceResource>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapGet("/{managedEventInstanceId:guid}", async (
                Guid managedEventInstanceId,
                [FromHeader(Name = SupportGrantEndpointExtensions.HeaderName)] Guid? supportGrantId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                if (supportGrantId is { } grantId)
                {
                    var grantUse = await sender.Send(
                        new AuthorizeSupportGrantInstanceActionCommand(
                            grantId,
                            managedEventInstanceId,
                            SupportGrantAction.ReadManagedInstance),
                        cancellationToken);
                    if (!grantUse.IsSuccess)
                    {
                        return grantUse.ToHttpResult(_ => TypedResults.NoContent());
                    }
                }

                var result = await sender.Send(
                    new GetManagedEventInstanceQuery(managedEventInstanceId),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    ManagedEventInstanceResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.ReadRatePolicy)
            .WithName("GetManagedEventInstance")
            .WithSummary("Gets one partner-owned managed Event instance")
            .Produces<ManagedEventInstanceResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/{managedEventInstanceId:guid}/provider-bindings/coolify", async (
                Guid managedEventInstanceId,
                BindExistingCoolifyResourcesRequest request,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new BindExistingCoolifyResourcesCommand(
                        managedEventInstanceId,
                        request.InfrastructureConnectionId,
                        request.ServerUuid,
                        request.ProjectUuid,
                        request.EnvironmentUuid,
                        request.ServiceUuid),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    ManagedInstanceProviderBindingsResource.From(managedEventInstanceId, value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.BindProviderResources, HttpMethods.Post)
            .WithName("BindExistingCoolifyResources")
            .WithSummary("Binds one verified pre-existing Coolify placement to a managed Event instance")
            .Produces<ManagedInstanceProviderBindingsResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/{managedEventInstanceId:guid}/registration-challenges", async (
                Guid managedEventInstanceId,
                HttpRequest httpRequest,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new IssueManagedInstanceRegistrationChallengeCommand(managedEventInstanceId),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    ManagedInstanceRegistrationChallengeResource.From(value, httpRequest)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.IssueRegistrationChallenge, HttpMethods.Post)
            .WithName("IssueManagedInstanceRegistrationChallenge")
            .WithSummary("Issues a single-use managed Event registration challenge")
            .Produces<ManagedInstanceRegistrationChallengeResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/{managedEventInstanceId:guid}/status:refresh", async (
                Guid managedEventInstanceId,
                [FromHeader(Name = SupportGrantEndpointExtensions.HeaderName)] Guid? supportGrantId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                if (supportGrantId is { } grantId)
                {
                    var grantUse = await sender.Send(
                        new AuthorizeSupportGrantInstanceActionCommand(
                            grantId,
                            managedEventInstanceId,
                            SupportGrantAction.ReconcileManagedInstanceStatus),
                        cancellationToken);
                    if (!grantUse.IsSuccess)
                    {
                        return grantUse.ToHttpResult(_ => TypedResults.NoContent());
                    }
                }

                var result = await sender.Send(
                    new RefreshManagedEventInstanceStatusCommand(managedEventInstanceId),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    ManagedEventInstanceStatusResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.RefreshStatus, HttpMethods.Post)
            .WithName("RefreshManagedEventInstanceStatus")
            .WithSummary("Refreshes bounded version, compatibility, and health state from Event")
            .Produces<ManagedEventInstanceStatusResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/{managedEventInstanceId:guid}/redeploy", async (
                Guid managedEventInstanceId,
                [FromHeader(Name = "Idempotency-Key")] string idempotencyKey,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new RedeployManagedEventInstanceCommand(
                        managedEventInstanceId,
                        idempotencyKey),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Accepted(
                    $"/api/operations/{value.Id}",
                    ProvisioningOperationResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Redeploy, HttpMethods.Post)
            .WithName("RedeployManagedEventInstance")
            .WithSummary("Schedules one durable Coolify service redeploy for a managed Event instance")
            .Produces<ProvisioningOperationResource>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/{managedEventInstanceId:guid}/restart", async (
                Guid managedEventInstanceId,
                [FromHeader(Name = "Idempotency-Key")] string idempotencyKey,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new RestartManagedEventInstanceCommand(
                        managedEventInstanceId,
                        idempotencyKey),
                    cancellationToken);
                return result.ToHttpResult(value => TypedResults.Accepted(
                    $"/api/operations/{value.Id}",
                    ProvisioningOperationResource.From(value)));
            })
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.WriteRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.Restart, HttpMethods.Post)
            .WithName("RestartManagedEventInstance")
            .WithSummary("Schedules one durable Coolify service restart for a managed Event instance")
            .Produces<ProvisioningOperationResource>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        app.MapPost("/api/managed-event-instances/{managedEventInstanceId:guid}/registration", async (
                Guid managedEventInstanceId,
                [FromHeader(Name = RegistrationChallengeHeader)] string registrationToken,
                CompleteManagedInstanceRegistrationRequest request,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                if (managedEventInstanceId != request.ManagedInstanceId)
                {
                    return Microsoft.AspNetCore.Http.Results.Problem(new Microsoft.AspNetCore.Mvc.ProblemDetails
                    {
                        Status = StatusCodes.Status400BadRequest,
                        Title = "Managed instance identifier mismatch",
                        Type = "urn:event-control-plane:problem:managed_instance_id_mismatch",
                        Detail = "The route and request managed instance identifiers must match.",
                        Extensions = { ["code"] = "managed_instance_id_mismatch" }
                    });
                }

                var result = await sender.Send(request.ToCommand(registrationToken), cancellationToken);
                return result.ToHttpResult(value => TypedResults.Ok(
                    ManagedInstanceRegistrationAcknowledgementResource.From(value)));
            })
            .AllowAnonymous()
            .WithMetadata(new RegistrationChallengeAuthenticationMetadata())
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.RegistrationRatePolicy)
            .WithMutationRelation(ControlPlaneMutationRelations.CompleteRegistration, HttpMethods.Post)
            .WithTags("Managed Event Instances")
            .WithName("CompleteManagedInstanceRegistration")
            .WithSummary("Completes one retry-safe managed Event registration attempt")
            .Produces<ManagedInstanceRegistrationAcknowledgementResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        return app;
    }

    private static IReadOnlyDictionary<string, ControlPlaneHalLink> CollectionLinks()
    {
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new("/api/managed-event-instances", "GET")
        };
        ControlPlaneMutationRelations.Add(
            links,
            ControlPlaneMutationRelations.Adopt,
            "/api/managed-event-instances/adopt",
            HttpMethods.Post,
            "managed_event_instance");
        return links;
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AdoptExistingEventInstanceRequest
{
    public required Guid CustomerAccountId { get; init; }
    public required string DisplayName { get; init; }
    public required EventDeploymentMode EventDeploymentMode { get; init; }
    public required ManagedEventEnvironment Environment { get; init; }
    public required Uri PublicEndpoint { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class BindExistingCoolifyResourcesRequest
{
    public required Guid InfrastructureConnectionId { get; init; }
    public required string ServerUuid { get; init; }
    public required string ProjectUuid { get; init; }
    public required string EnvironmentUuid { get; init; }
    public required string ServiceUuid { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CompleteManagedInstanceRegistrationRequest
{
    public required Guid RegistrationAttemptId { get; init; }
    public required Guid ManagedInstanceId { get; init; }
    public required Guid EventInstanceId { get; init; }
    public required string RequestHash { get; init; }
    public required string ManagementApiVersion { get; init; }
    public required string EventVersion { get; init; }
    public required EventDeploymentMode DeploymentMode { get; init; }
    public required ManagedInstanceCredentialRequest EventToControlPlaneCredential { get; init; }
    public required ManagedInstanceCredentialRequest ControlPlaneToEventCredential { get; init; }

    internal CompleteManagedInstanceRegistrationCommand ToCommand(string registrationToken) =>
        new(
            ManagedInstanceId,
            RegistrationAttemptId,
            EventInstanceId,
            registrationToken,
            RequestHash,
            ManagementApiVersion,
            EventVersion,
            DeploymentMode,
            EventToControlPlaneCredential.ToInput(),
            ControlPlaneToEventCredential.ToInput());
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ManagedInstanceCredentialRequest
{
    public required string KeyId { get; init; }
    public required string Secret { get; init; }
    public required IReadOnlyList<string> Scopes { get; init; }
    public required DateTime ExpiresAt { get; init; }

    internal ManagedInstanceCredentialInput ToInput() => new(KeyId, Secret, Scopes, ExpiresAt);
}

public sealed record ManagedEventInstanceSummaryResource(
    Guid Id,
    Guid CustomerAccountId,
    string DisplayName,
    EventDeploymentMode EventDeploymentMode,
    ManagedEventEnvironment Environment,
    ManagedEventInstanceOrigin Origin,
    Uri PublicEndpoint,
    string? EventVersion,
    InstanceRegistrationState RegistrationState,
    InstanceTrustState TrustState,
    InstanceCompatibilityState CompatibilityState,
    DateTimeOffset UpdatedAt,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static ManagedEventInstanceSummaryResource From(ManagedEventInstanceSummaryView instance) =>
        new(
            instance.Id,
            instance.CustomerAccountId,
            instance.DisplayName,
            instance.EventDeploymentMode,
            instance.Environment,
            instance.Origin,
            instance.PublicEndpoint,
            instance.EventVersion,
            instance.RegistrationState,
            instance.TrustState,
            instance.CompatibilityState,
            instance.UpdatedAt,
            new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
            {
                ["self"] = new($"/api/managed-event-instances/{instance.Id}", "GET")
            });
}

public sealed record ManagedEventInstanceResource(
    Guid Id,
    Guid CustomerAccountId,
    Guid? DeploymentId,
    string DisplayName,
    EventDeploymentMode EventDeploymentMode,
    ManagedEventEnvironment Environment,
    ManagedEventInstanceOrigin Origin,
    Uri PublicEndpoint,
    Uri? ManagementEndpoint,
    Guid? EventInstanceId,
    string? EventVersion,
    string? ManagementApiVersion,
    InstanceRegistrationState RegistrationState,
    InstanceTrustState TrustState,
    InstanceCompatibilityState CompatibilityState,
    IReadOnlyList<ManagedInstanceProviderBindingResource> ProviderBindings,
    ManagedEventInstanceHealthResource? LatestHealth,
    ProviderReconciliationResource? LatestProviderReconciliation,
    IReadOnlyList<ManagedInstanceOperationalCapabilityResource> OperationalCapabilities,
    IReadOnlyList<ManagedInstanceOperationalWarningResource> OperationalWarnings,
    IReadOnlyList<ManagedInstanceIncidentResource> Incidents,
    IReadOnlyList<ManagedInstanceOperationalEventResource> OperationalEvents,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static ManagedEventInstanceResource From(ManagedEventInstanceView instance)
    {
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new($"/api/managed-event-instances/{instance.Id}", "GET")
        };
        if (instance.CanBindProviderResources)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.BindProviderResources,
                $"/api/managed-event-instances/{instance.Id}/provider-bindings/coolify",
                HttpMethods.Post,
                "managed_event_instance",
                resourceFacts: InstanceFacts(instance));
        }

        if (instance.CanIssueRegistrationChallenge)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.IssueRegistrationChallenge,
                $"/api/managed-event-instances/{instance.Id}/registration-challenges",
                HttpMethods.Post,
                "managed_event_instance",
                resourceFacts: InstanceFacts(instance));
        }

        if (instance.CanRefreshStatus)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.RefreshStatus,
                $"/api/managed-event-instances/{instance.Id}/status:refresh",
                HttpMethods.Post,
                "managed_event_instance",
                resourceFacts: InstanceFacts(instance));
        }

        if (instance.CanRestart)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.Restart,
                $"/api/managed-event-instances/{instance.Id}/restart",
                HttpMethods.Post,
                "managed_event_instance",
                resourceFacts: InstanceFacts(instance));
        }

        if (instance.CanRedeploy)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.Redeploy,
                $"/api/managed-event-instances/{instance.Id}/redeploy",
                HttpMethods.Post,
                "managed_event_instance",
                resourceFacts: InstanceFacts(instance));
        }

        if (instance.DeploymentId is not null)
        {
            links["provider-reconciliations"] = new(
                $"/api/managed-event-instances/{instance.Id}/provider-reconciliations",
                "GET");
        }

        if (instance.CanReconcileProvider)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.ReconcileProvider,
                $"/api/managed-event-instances/{instance.Id}/provider:reconcile",
                HttpMethods.Post,
                "provider_reconciliation",
                resourceFacts: InstanceFacts(instance));
        }

        return new(
            instance.Id,
            instance.CustomerAccountId,
            instance.DeploymentId,
            instance.DisplayName,
            instance.EventDeploymentMode,
            instance.Environment,
            instance.Origin,
            instance.PublicEndpoint,
            instance.ManagementEndpoint,
            instance.EventInstanceId,
            instance.EventVersion,
            instance.ManagementApiVersion,
            instance.RegistrationState,
            instance.TrustState,
            instance.CompatibilityState,
            instance.ProviderBindings.Select(ManagedInstanceProviderBindingResource.From).ToArray(),
            instance.LatestHealth is null
                ? null
                : ManagedEventInstanceHealthResource.From(instance.LatestHealth),
            instance.LatestProviderReconciliation is null
                ? null
                : ProviderReconciliationResource.From(instance.LatestProviderReconciliation),
            instance.OperationalCapabilities.Select(ManagedInstanceOperationalCapabilityResource.From).ToArray(),
            instance.OperationalWarnings.Select(ManagedInstanceOperationalWarningResource.From).ToArray(),
            instance.Incidents.Select(ManagedInstanceIncidentResource.From).ToArray(),
            instance.OperationalEvents.Select(ManagedInstanceOperationalEventResource.From).ToArray(),
            instance.CreatedAt,
            instance.UpdatedAt,
            links);
    }

    private static CerbosResourceFacts InstanceFacts(ManagedEventInstanceView instance) =>
        new(
            instance.Id,
            CustomerAccountId: instance.CustomerAccountId,
            Status: instance.RegistrationState.ToString());
}

public sealed record ManagedInstanceOperationalCapabilityResource(
    string Capability,
    ManagedInstanceOperationalCapabilityState State,
    string ReasonCode,
    string Description,
    Uri? DeepLink)
{
    internal static ManagedInstanceOperationalCapabilityResource From(
        ManagedInstanceOperationalCapabilityView capability) =>
        new(
            capability.Capability,
            capability.State,
            capability.ReasonCode,
            capability.Description,
            capability.DeepLink);
}

public sealed record ManagedInstanceOperationalWarningResource(
    string Code,
    Event.ControlPlane.Domain.Observability.IncidentSeverity Severity,
    string Message,
    DateTimeOffset? ObservedAt)
{
    internal static ManagedInstanceOperationalWarningResource From(
        ManagedInstanceOperationalWarningView warning) =>
        new(
            warning.Code,
            warning.Severity,
            warning.Message,
            warning.ObservedAt);
}

public sealed record ManagedInstanceIncidentResource(
    Guid Id,
    string Code,
    Event.ControlPlane.Domain.Observability.IncidentSeverity Severity,
    Event.ControlPlane.Domain.Observability.IncidentStatus Status,
    string Title,
    DateTimeOffset OpenedAt,
    DateTimeOffset UpdatedAt)
{
    internal static ManagedInstanceIncidentResource From(ManagedInstanceIncidentView incident) =>
        new(
            incident.Id,
            incident.Code,
            incident.Severity,
            incident.Status,
            incident.Title,
            incident.OpenedAt,
            incident.UpdatedAt);
}

public sealed record ManagedInstanceOperationalEventResource(
    string Category,
    string Code,
    string State,
    string? DetailCode,
    Guid? OperationId,
    DateTimeOffset OccurredAt)
{
    internal static ManagedInstanceOperationalEventResource From(
        ManagedInstanceOperationalEventView operationEvent) =>
        new(
            operationEvent.Category,
            operationEvent.Code,
            operationEvent.State,
            operationEvent.DetailCode,
            operationEvent.OperationId,
            operationEvent.OccurredAt);
}

public sealed record ManagedEventInstanceHealthResource(
    Event.ControlPlane.Domain.Observability.InstanceHealthState HealthState,
    InstanceCompatibilityState CompatibilityState,
    string EventVersion,
    DateTimeOffset ObservedAt,
    DateTimeOffset ReceivedAt)
{
    public static ManagedEventInstanceHealthResource From(ManagedEventInstanceHealthView health) =>
        new(
            health.HealthState,
            health.CompatibilityState,
            health.EventVersion,
            health.ObservedAt,
            health.ReceivedAt);
}

public sealed record ManagedInstanceProviderBindingResource(
    Guid Id,
    Guid InfrastructureConnectionId,
    ManagedInstanceProviderResourceKind Kind,
    ManagedInstanceProviderResourceRole Role,
    string ExternalReference,
    ProviderResourceOwnership Ownership,
    DateTimeOffset FirstObservedAt,
    DateTimeOffset LastObservedAt)
{
    internal static ManagedInstanceProviderBindingResource From(
        ManagedInstanceProviderResourceBindingView binding) =>
        new(
            binding.Id,
            binding.InfrastructureConnectionId,
            binding.Kind,
            binding.Role,
            binding.ExternalReference,
            binding.Ownership,
            binding.FirstObservedAt,
            binding.LastObservedAt);
}

public sealed record ManagedInstanceProviderBindingsResource(
    Guid ManagedEventInstanceId,
    IReadOnlyList<ManagedInstanceProviderBindingResource> Items,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static ManagedInstanceProviderBindingsResource From(
        Guid managedEventInstanceId,
        IReadOnlyList<ManagedInstanceProviderResourceBindingView> bindings) =>
        new(
            managedEventInstanceId,
            bindings.Select(ManagedInstanceProviderBindingResource.From).ToArray(),
            new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
            {
                ["instance"] = new(
                    $"/api/managed-event-instances/{managedEventInstanceId}",
                    "GET")
            });
}

public sealed record ManagedInstanceRegistrationChallengeResource(
    Guid ManagedEventInstanceId,
    string RegistrationToken,
    DateTimeOffset ExpiresAt,
    IReadOnlyDictionary<string, string> EnvironmentVariables,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static ManagedInstanceRegistrationChallengeResource From(
        ManagedInstanceRegistrationChallengeView challenge,
        HttpRequest request)
    {
        var controlPlaneUrl = $"{request.Scheme}://{request.Host}{request.PathBase}".TrimEnd('/');
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["instance"] = new(
                $"/api/managed-event-instances/{challenge.ManagedEventInstanceId}",
                "GET")
        };
        ControlPlaneMutationRelations.Add(
            links,
            ControlPlaneMutationRelations.CompleteRegistration,
            $"/api/managed-event-instances/{challenge.ManagedEventInstanceId}/registration",
            HttpMethods.Post,
            "managed_instance_registration",
            resourceFacts: new CerbosResourceFacts(challenge.ManagedEventInstanceId));
        return new(
            challenge.ManagedEventInstanceId,
            challenge.RegistrationToken,
            challenge.ExpiresAt,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [EventManagementContract.ManagedModeEnvironmentVariable] = "true",
                [EventManagementContract.ControlPlaneUrlEnvironmentVariable] = controlPlaneUrl,
                [EventManagementContract.ManagedInstanceIdEnvironmentVariable] =
                    challenge.ManagedEventInstanceId.ToString("D"),
                [EventManagementContract.RegistrationTokenEnvironmentVariable] = challenge.RegistrationToken
            },
            links);
    }
}

public sealed record ManagedInstanceRegistrationAcknowledgementResource(
    Guid ManagedInstanceId,
    Guid RegistrationAttemptId,
    string RegistrationState,
    Uri ManagementEndpoint,
    bool Replay)
{
    public static ManagedInstanceRegistrationAcknowledgementResource From(
        ManagedInstanceRegistrationAcknowledgement acknowledgement) =>
        new(
            acknowledgement.ManagedInstanceId,
            acknowledgement.RegistrationAttemptId,
            acknowledgement.RegistrationState,
            acknowledgement.ManagementEndpoint,
            acknowledgement.Replay);
}

public sealed record ManagedEventInstanceStatusResource(
    Guid ManagedEventInstanceId,
    Guid EventInstanceId,
    EventDeploymentMode DeploymentMode,
    string EventVersion,
    string ManagementApiVersion,
    InstanceCompatibilityState CompatibilityState,
    Event.ControlPlane.Domain.Observability.InstanceHealthState HealthState,
    DateTimeOffset ObservedAt,
    DateTimeOffset RefreshedAt,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static ManagedEventInstanceStatusResource From(ManagedEventInstanceStatusView status)
    {
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["instance"] = new(
                $"/api/managed-event-instances/{status.ManagedEventInstanceId}",
                "GET")
        };
        ControlPlaneMutationRelations.Add(
            links,
            ControlPlaneMutationRelations.RefreshStatus,
            $"/api/managed-event-instances/{status.ManagedEventInstanceId}/status:refresh",
            HttpMethods.Post,
            "managed_event_instance",
            resourceFacts: new CerbosResourceFacts(
                status.ManagedEventInstanceId,
                Status: status.HealthState.ToString()));
        return new(
            status.ManagedEventInstanceId,
            status.EventInstanceId,
            status.DeploymentMode,
            status.EventVersion,
            status.ManagementApiVersion,
            status.CompatibilityState,
            status.HealthState,
            status.ObservedAt,
            status.RefreshedAt,
            links);
    }
}
