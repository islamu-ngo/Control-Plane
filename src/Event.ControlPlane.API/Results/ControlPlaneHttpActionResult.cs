// ABOUTME: Adapts an existing ASP.NET Core HTTP result for inspectable MVC action-result execution.
// ABOUTME: Preserves the exact Minimal API response while exposing its value to global MVC filters.

using Microsoft.AspNetCore.Mvc;

namespace Event.ControlPlane.API.Results;

internal sealed class ControlPlaneHttpActionResult(IResult result) : ActionResult
{
    internal IResult Result { get; } = result;

    public override Task ExecuteResultAsync(ActionContext context) =>
        Result.ExecuteAsync(context.HttpContext);
}
