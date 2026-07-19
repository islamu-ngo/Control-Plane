// ABOUTME: Maps authorization, validation, and unexpected API exceptions to stable secret-safe RFC7807 responses.
// ABOUTME: Preserves distinct authentication, not-found, forbidden, and dependency-unavailable semantics.

using Event.ControlPlane.API.Platform;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.API.ProblemDetails;

internal sealed class RequestAuthorizationExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<RequestAuthorizationExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is not RequestAuthorizationException authorizationException)
        {
            return false;
        }

        (int status, string title) = authorizationException.Error.Category switch
        {
            ApplicationErrorCategory.Authentication =>
                (StatusCodes.Status401Unauthorized, "Authentication Required"),
            ApplicationErrorCategory.NotFound =>
                (StatusCodes.Status404NotFound, "Not Found"),
            ApplicationErrorCategory.Dependency =>
                (StatusCodes.Status503ServiceUnavailable, "Authorization Service Unavailable"),
            _ => (StatusCodes.Status403Forbidden, "Forbidden")
        };
        logger.LogWarning(
            "Application authorization rejected request with code {AuthorizationCode}",
            authorizationException.Error.Code);
        httpContext.Response.StatusCode = status;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new Microsoft.AspNetCore.Mvc.ProblemDetails
            {
                Status = status,
                Title = title,
                Type = $"urn:event-control-plane:problem:{authorizationException.Error.Code}",
                Detail = authorizationException.Error.RedactedMessage,
                Instance = httpContext.Request.Path,
                Extensions = { ["code"] = authorizationException.Error.Code }
            }
        });
    }
}

internal sealed class ValidationExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<ValidationExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is not ValidationException validationException)
        {
            return false;
        }

        var errors = validationException.Errors
            .GroupBy(error => error.PropertyName, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.Select(error => error.ErrorMessage).Distinct(StringComparer.Ordinal).ToArray(),
                StringComparer.Ordinal);
        logger.LogWarning(
            "Request validation failed for fields {ValidationFields}",
            errors.Keys.Order(StringComparer.Ordinal).ToArray());
        httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new Microsoft.AspNetCore.Mvc.ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Validation Failed",
                Type = "urn:event-control-plane:problem:validation",
                Detail = "One or more request values are invalid.",
                Instance = httpContext.Request.Path,
                Extensions =
                {
                    ["code"] = "validation_failed",
                    ["errors"] = errors
                }
            }
        });
    }
}

internal sealed class RequestTransportExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<RequestTransportExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            return true;
        }

        var mapping = exception switch
        {
            BadHttpRequestException => new ProblemMapping(
                StatusCodes.Status400BadRequest,
                "invalid_request",
                "Invalid Request",
                "The request body, headers, or route values are invalid."),
            InvalidJsonRequestException => new ProblemMapping(
                StatusCodes.Status400BadRequest,
                "invalid_json",
                "Invalid JSON",
                "The JSON request body is invalid."),
            TransactionCommitUnknownException => new ProblemMapping(
                StatusCodes.Status500InternalServerError,
                "transaction_commit_unknown",
                "Transaction Result Unknown",
                "The transaction result could not be confirmed. Do not retry automatically."),
            DbUpdateConcurrencyException or UnitOfWorkConcurrencyException => new ProblemMapping(
                StatusCodes.Status409Conflict,
                "concurrency_conflict",
                "Conflict",
                "The resource changed while the request was being processed."),
            TimeoutException or OperationCanceledException => new ProblemMapping(
                StatusCodes.Status504GatewayTimeout,
                "request_timeout",
                "Gateway Timeout",
                "The request did not complete within its bounded timeout."),
            _ => null
        };
        if (mapping is null)
        {
            return false;
        }

        logger.LogWarning(
            "Request transport failure mapped to {ProblemCode}",
            mapping.Code);
        httpContext.Response.StatusCode = mapping.Status;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new Microsoft.AspNetCore.Mvc.ProblemDetails
            {
                Status = mapping.Status,
                Title = mapping.Title,
                Type = $"urn:event-control-plane:problem:{mapping.Code}",
                Detail = mapping.Detail,
                Instance = httpContext.Request.Path,
                Extensions = { ["code"] = mapping.Code }
            }
        });
    }

    private sealed record ProblemMapping(
        int Status,
        string Code,
        string Title,
        string Detail);
}

internal sealed class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        logger.LogError(
            "Unhandled API exception {ExceptionType} for trace {TraceId} and correlation {CorrelationId}",
            exception.GetType().FullName,
            httpContext.TraceIdentifier,
            httpContext.Items[ControlPlaneApiPlatformExtensions.CorrelationItemKey]);
        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new Microsoft.AspNetCore.Mvc.ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "Unexpected Error",
                Type = "urn:event-control-plane:problem:unexpected",
                Detail = "An unexpected error occurred.",
                Instance = httpContext.Request.Path,
                Extensions = { ["code"] = "unexpected_error" }
            }
        });
    }
}
