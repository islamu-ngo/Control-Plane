// ABOUTME: Exposes the authenticated one-time initialization ceremony and its open-only HAL affordances.
// ABOUTME: Maps secret-safe bootstrap outcomes without allowing Pending operators into ordinary APIs.

using System.Text.Json.Serialization;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.Application.Features.Initialization;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.AspNetCore.Mvc;

namespace Event.ControlPlane.API.Initialization;

public static class ControlPlaneInitializationEndpointExtensions
{
    public static WebApplication MapControlPlaneInitializationEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/initialization")
            .AddEndpointFilter<ControlPlaneHalAuthorizationFilter>()
            .RequireAuthorization(ControlPlaneJwtAuthenticationExtensions.HumanBootstrapPolicy)
            .RequireRateLimiting(ControlPlaneApiPlatformExtensions.RegistrationRatePolicy)
            .WithTags("Initialization");

        group.MapGet("", async (
                [FromServices] ControlPlaneBootstrapService service,
                CancellationToken cancellationToken) =>
            TypedResults.Ok(ControlPlaneInitializationResource.From(
                await service.IsOpenAsync(cancellationToken))))
            .WithName("GetControlPlaneInitialization")
            .WithSummary("Gets the authenticated Control Plane initialization state")
            .Produces<ControlPlaneInitializationResource>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/proof", async (
                IssueBootstrapProofRequest request,
                [FromServices] ControlPlaneBootstrapService service,
                CancellationToken cancellationToken) =>
            BootstrapHttpResults.Issue(await service.IssueProofAsync(
                request.DeploymentSecret?.AsMemory() ?? ReadOnlyMemory<char>.Empty,
                cancellationToken)))
            .WithMutationRelation(ControlPlaneMutationRelations.IssueBootstrapProof, HttpMethods.Post)
            .WithName("IssueBootstrapProof")
            .WithSummary("Issues a short-lived subject-bound bootstrap proof")
            .Produces<BootstrapProofResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status504GatewayTimeout)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/owner", async (
                ClaimFirstOwnerRequest request,
                [FromServices] ControlPlaneBootstrapService service,
                CancellationToken cancellationToken) =>
            BootstrapHttpResults.Claim(await service.ClaimFirstOwnerAsync(
                request.Proof?.AsMemory() ?? ReadOnlyMemory<char>.Empty,
                cancellationToken)))
            .WithMutationRelation(ControlPlaneMutationRelations.ClaimFirstOwner, HttpMethods.Post)
            .WithName("ClaimFirstOwner")
            .WithSummary("Consumes a bootstrap proof and claims the first Owner")
            .Produces<BootstrapClaimResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status410Gone)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status504GatewayTimeout)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        group.MapPost("/secret", async (
                RotateBootstrapSecretRequest request,
                [FromServices] ControlPlaneBootstrapService service,
                CancellationToken cancellationToken) =>
            BootstrapHttpResults.Rotate(await service.RotateDeploymentSecretAsync(
                request.CurrentSecret?.AsMemory() ?? ReadOnlyMemory<char>.Empty,
                request.ReplacementSecret?.AsMemory() ?? ReadOnlyMemory<char>.Empty,
                cancellationToken)))
            .WithMutationRelation(ControlPlaneMutationRelations.RotateBootstrapSecret, HttpMethods.Post)
            .WithName("RotateBootstrapSecret")
            .WithSummary("Rotates the deployment bootstrap secret while initialization is open")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status504GatewayTimeout)
            .WithRequestTimeout(ControlPlaneApiPlatformExtensions.RequestTimeoutPolicy);

        return app;
    }
}

public sealed record ControlPlaneInitializationResource(
    bool IsOpen,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static ControlPlaneInitializationResource From(bool isOpen)
    {
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new("/api/initialization", HttpMethods.Get)
        };
        if (isOpen)
        {
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.IssueBootstrapProof,
                "/api/initialization/proof",
                HttpMethods.Post,
                "control_plane_initialization");
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.ClaimFirstOwner,
                "/api/initialization/owner",
                HttpMethods.Post,
                "control_plane_initialization");
            ControlPlaneMutationRelations.Add(
                links,
                ControlPlaneMutationRelations.RotateBootstrapSecret,
                "/api/initialization/secret",
                HttpMethods.Post,
                "control_plane_initialization");
        }

        return new ControlPlaneInitializationResource(isOpen, links);
    }
}

public sealed record IssueBootstrapProofRequest(string? DeploymentSecret)
{
    public override string ToString() => nameof(IssueBootstrapProofRequest);
}

public sealed record ClaimFirstOwnerRequest(string? Proof)
{
    public override string ToString() => nameof(ClaimFirstOwnerRequest);
}

public sealed record RotateBootstrapSecretRequest(string? CurrentSecret, string? ReplacementSecret)
{
    public override string ToString() => nameof(RotateBootstrapSecretRequest);
}

public sealed record BootstrapProofResponse(string Proof, DateTimeOffset ExpiresAt);

public sealed record BootstrapClaimResponse(Guid OperatorAccountId, bool AlreadyClaimed);

public static class BootstrapHttpResults
{
    public static IResult Issue(BootstrapProofIssueResult result) => result.Status switch
    {
        BootstrapProofIssueStatus.Issued when result.Proof is not null && result.ExpiresAt is not null =>
            TypedResults.Ok(new BootstrapProofResponse(result.Proof, result.ExpiresAt.Value)),
        BootstrapProofIssueStatus.Closed => Problem(StatusCodes.Status409Conflict, "bootstrap_closed"),
        BootstrapProofIssueStatus.InvalidSecret => Problem(StatusCodes.Status403Forbidden, "bootstrap_invalid"),
        _ => Problem(StatusCodes.Status409Conflict, "bootstrap_conflict")
    };

    public static IResult Claim(BootstrapClaimResult result) => result.Status switch
    {
        BootstrapClaimStatus.Claimed when result.OperatorAccountId is { } operatorAccountId =>
            TypedResults.Ok(new BootstrapClaimResponse(operatorAccountId, false)),
        BootstrapClaimStatus.AlreadyClaimed when result.OperatorAccountId is { } operatorAccountId =>
            TypedResults.Ok(new BootstrapClaimResponse(operatorAccountId, true)),
        BootstrapClaimStatus.Closed => Problem(StatusCodes.Status409Conflict, "bootstrap_closed"),
        BootstrapClaimStatus.Expired => Problem(StatusCodes.Status410Gone, "bootstrap_expired"),
        BootstrapClaimStatus.Consumed => Problem(StatusCodes.Status409Conflict, "bootstrap_consumed"),
        BootstrapClaimStatus.Invalid => Problem(StatusCodes.Status400BadRequest, "bootstrap_invalid"),
        _ => Problem(StatusCodes.Status409Conflict, "bootstrap_conflict")
    };

    public static IResult Rotate(BootstrapSecretRotationStatus status) => status switch
    {
        BootstrapSecretRotationStatus.Rotated => TypedResults.NoContent(),
        BootstrapSecretRotationStatus.Closed => Problem(StatusCodes.Status409Conflict, "bootstrap_closed"),
        BootstrapSecretRotationStatus.InvalidSecret => Problem(StatusCodes.Status403Forbidden, "bootstrap_invalid"),
        _ => Problem(StatusCodes.Status409Conflict, "bootstrap_conflict")
    };

    private static IResult Problem(int status, string code) =>
        Microsoft.AspNetCore.Http.Results.Problem(new Microsoft.AspNetCore.Mvc.ProblemDetails
        {
            Status = status,
            Title = ReasonPhrases.GetReasonPhrase(status),
            Type = $"urn:event-control-plane:problem:{code}",
            Detail = code switch
            {
                "bootstrap_closed" => "Control Plane initialization is permanently closed.",
                "bootstrap_expired" => "The bootstrap proof has expired.",
                "bootstrap_consumed" => "The bootstrap proof has already been consumed.",
                "bootstrap_conflict" => "The authenticated operator cannot complete this bootstrap operation.",
                _ => "The bootstrap credential is invalid."
            },
            Extensions = { ["code"] = code }
        });
}
