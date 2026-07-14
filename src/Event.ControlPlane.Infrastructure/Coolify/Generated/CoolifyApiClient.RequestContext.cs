// ABOUTME: Extends generated Coolify requests with the opaque server-side authentication context.
// ABOUTME: Keeps generated source deterministic while allowing the transport handler to enforce origin policy.

namespace Event.ControlPlane.Infrastructure.Coolify.Generated;

public partial class CoolifyApiClient
{
    internal Event.ControlPlane.Infrastructure.Coolify.CoolifyRequestContext? RequestContext { get; set; }

    partial void PrepareRequest(HttpClient client, HttpRequestMessage request, string url)
    {
        if (RequestContext is null)
        {
            throw new InvalidOperationException("A Coolify request context is required.");
        }

        request.Options.Set(
            Event.ControlPlane.Infrastructure.Coolify.CoolifyRequestContext.Key,
            RequestContext);
    }
}
