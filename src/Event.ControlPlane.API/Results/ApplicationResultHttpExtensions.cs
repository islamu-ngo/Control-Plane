// ABOUTME: Maps Application command outcomes to stable secret-safe HTTP success or RFC7807 results.
// ABOUTME: Centralizes error category/status translation without introducing HTTP concerns into Application.

using Event.ControlPlane.Application.Common;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace Event.ControlPlane.API.Results;

internal static class ApplicationResultHttpExtensions
{
    public static IResult ToHttpResult<T>(
        this CommandResult<T> result,
        Func<T, IResult> success)
    {
        if (result.IsSuccess)
        {
            return success(result.Value!);
        }

        var error = result.Error!;
        var status = StatusCode(error);
        return Microsoft.AspNetCore.Http.Results.Problem(new Microsoft.AspNetCore.Mvc.ProblemDetails
        {
            Status = status,
            Title = ReasonPhrases.GetReasonPhrase(status),
            Type = $"urn:event-control-plane:problem:{error.Code}",
            Detail = error.RedactedMessage,
            Extensions = { ["code"] = error.Code }
        });
    }

    public static ActionResult ToActionResult<T>(
        this CommandResult<T> result,
        Func<T, IResult> success) =>
        new ControlPlaneHttpActionResult(result.ToHttpResult(success));

    private static int StatusCode(ApplicationError error)
    {
        if (error.Code == "coolify_rate_limited")
        {
            return StatusCodes.Status429TooManyRequests;
        }

        return error.Category switch
        {
            ApplicationErrorCategory.Validation => StatusCodes.Status400BadRequest,
            ApplicationErrorCategory.Authentication => StatusCodes.Status401Unauthorized,
            ApplicationErrorCategory.Authorization => StatusCodes.Status403Forbidden,
            ApplicationErrorCategory.NotFound => StatusCodes.Status404NotFound,
            ApplicationErrorCategory.Conflict => StatusCodes.Status409Conflict,
            ApplicationErrorCategory.Dependency => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status500InternalServerError
        };
    }
}
