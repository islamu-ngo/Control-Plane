// ABOUTME: Measures MediatR requests and emits bounded warning or error telemetry at fixed thresholds.
// ABOUTME: Reports only request type and elapsed time, never request content or provider response data.

using System.Diagnostics;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Event.ControlPlane.Application.Behaviors;

public sealed class PerformanceBehavior<TRequest, TResponse>(
    ILogger<PerformanceBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private static readonly TimeSpan WarningThreshold = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan ErrorThreshold = TimeSpan.FromSeconds(2);

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        var startedAt = Stopwatch.GetTimestamp();
        try
        {
            return await next(cancellationToken);
        }
        finally
        {
            var elapsed = Stopwatch.GetElapsedTime(startedAt);
            if (elapsed >= ErrorThreshold)
            {
                logger.LogError(
                    "Application request {RequestType} exceeded the error threshold in {ElapsedMilliseconds}ms",
                    typeof(TRequest).Name,
                    elapsed.TotalMilliseconds);
            }
            else if (elapsed >= WarningThreshold)
            {
                logger.LogWarning(
                    "Application request {RequestType} exceeded the warning threshold in {ElapsedMilliseconds}ms",
                    typeof(TRequest).Name,
                    elapsed.TotalMilliseconds);
            }
        }
    }
}
