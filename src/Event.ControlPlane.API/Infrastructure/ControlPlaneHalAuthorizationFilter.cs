// ABOUTME: Filters HAL mutation links through one response-scoped authorization-service invocation.
// ABOUTME: Uses bounded provider batches and fails the complete response closed when authorization is unavailable.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;

namespace Event.ControlPlane.API.Infrastructure;

public sealed class ControlPlaneHalAuthorizationFilter(
    ICurrentActor actor,
    ICerbosDecisionClient decisionClient) : IEndpointFilter
{
    private readonly ControlPlaneHalAuthorizationProcessor _processor = new(actor, decisionClient);

    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        object? result = await next(context);
        return await AuthorizeResultAsync(result, context.HttpContext.RequestAborted);
    }

    internal async Task<object?> AuthorizeResultAsync(
        object? result,
        CancellationToken cancellationToken)
    {
        if (result is not IValueHttpResult { Value: { } value })
        {
            return result;
        }

        Microsoft.AspNetCore.Mvc.ProblemDetails? problem = await _processor.AuthorizeAsync(
            value,
            cancellationToken);
        return problem is null
            ? result
            : global::Microsoft.AspNetCore.Http.Results.Problem(problem);
    }
}
