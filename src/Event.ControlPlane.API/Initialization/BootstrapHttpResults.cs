// ABOUTME: Maps initialization outcomes to stable secret-safe HTTP success and RFC7807 results.
// ABOUTME: Preserves one-time bootstrap conflict, expiry, credential, and closure semantics.

using Event.ControlPlane.Application.Features.Initialization;
using Microsoft.AspNetCore.WebUtilities;

namespace Event.ControlPlane.API.Initialization;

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
