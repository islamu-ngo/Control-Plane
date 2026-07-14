// ABOUTME: Projects the normalized API correlation identifier into the Application request-context boundary.
// ABOUTME: Falls back to the transport trace identifier without exposing headers or other HTTP state.

using Event.ControlPlane.Application.Abstractions;
using Microsoft.AspNetCore.Http;

namespace Event.ControlPlane.Infrastructure.Authentication;

internal sealed class HttpRequestContext(IHttpContextAccessor httpContextAccessor) : IRequestContext
{
    public string CorrelationId
    {
        get
        {
            var context = httpContextAccessor.HttpContext;
            return context?.Items[RequestContextKeys.CorrelationId] as string
                ?? context?.TraceIdentifier
                ?? "background";
        }
    }
}
