// ABOUTME: Applies the shared HAL authorization processor to MVC response values before serialization.
// ABOUTME: Replaces unavailable results with the same fail-closed RFC7807 response used by Minimal APIs.

using ControlPlane.API.Results;
using ControlPlane.Application.Abstractions;
using ControlPlane.Application.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace ControlPlane.API.Infrastructure;

public sealed class ControlPlaneHalAuthorizationMvcFilter(
    ICurrentActor actor,
    ICerbosDecisionClient decisionClient) : IAsyncResultFilter
{
    private readonly ControlPlaneHalAuthorizationProcessor _processor = new(actor, decisionClient);

    public async Task OnResultExecutionAsync(
        ResultExecutingContext context,
        ResultExecutionDelegate next)
    {
        object? value = context.Result switch
        {
            ControlPlaneHttpActionResult
            {
                Result: IValueHttpResult { Value: { } resultValue }
            } => resultValue,
            ObjectResult { Value: { } objectValue } => objectValue,
            JsonResult { Value: { } jsonValue } => jsonValue,
            _ => null
        };
        if (value is not null)
        {
            Microsoft.AspNetCore.Mvc.ProblemDetails? problem = await _processor.AuthorizeAsync(
                value,
                context.HttpContext.RequestAborted);
            if (problem is not null)
            {
                context.Result = new ControlPlaneHttpActionResult(
                    Microsoft.AspNetCore.Http.Results.Problem(problem));
            }
        }

        await next();
    }
}
