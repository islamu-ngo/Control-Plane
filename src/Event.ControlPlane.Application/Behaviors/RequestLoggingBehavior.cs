// ABOUTME: Logs only redacted MediatR request identity, actor identity, outcome, and elapsed time.
// ABOUTME: Deliberately excludes request payloads and exception details from structured logs.

using System.Diagnostics;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Observability;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Event.ControlPlane.Application.Behaviors;

public sealed class RequestLoggingBehavior<TRequest, TResponse>(
    ICurrentActor currentActor,
    ILogger<RequestLoggingBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        var startedAt = Stopwatch.GetTimestamp();
        var requestType = typeof(TRequest).Name;
        var actor = currentActor.IsAuthenticated
            ? currentActor.Kind.ToString()
            : "anonymous";
        using var activity = ControlPlaneTelemetry.StartActivity("cqrs.request");
        activity?.SetTag("request.type", requestType);
        activity?.SetTag("actor.kind", actor);

        try
        {
            var response = await next(cancellationToken);
            var outcome = response is IApplicationResult { IsSuccess: false }
                ? "rejected"
                : "succeeded";
            Complete(activity, requestType, actor, outcome, startedAt);
            return response;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Complete(activity, requestType, actor, "cancelled", startedAt);
            throw;
        }
        catch
        {
            Complete(activity, requestType, actor, "failed", startedAt);
            throw;
        }
    }

    private void Complete(
        Activity? activity,
        string requestType,
        string actor,
        string outcome,
        long startedAt)
    {
        var elapsed = Stopwatch.GetElapsedTime(startedAt);
        activity?.SetTag("outcome", outcome);
        activity?.SetStatus(outcome is "succeeded" ? ActivityStatusCode.Ok : ActivityStatusCode.Error);
        ControlPlaneTelemetry.RecordCqrs(requestType, outcome, elapsed);
        logger.LogInformation(
            "Application request {RequestType} for {Actor} completed with {Outcome} in {ElapsedMilliseconds}ms",
            requestType,
            actor,
            outcome,
            elapsed.TotalMilliseconds);
    }
}
