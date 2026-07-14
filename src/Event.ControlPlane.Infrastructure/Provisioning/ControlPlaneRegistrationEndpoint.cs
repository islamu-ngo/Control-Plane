// ABOUTME: Exposes the configured public Control Plane registration origin to deployment orchestration.
// ABOUTME: Keeps deployment callbacks independent from ASP.NET request origins and reverse-proxy headers.

using Event.ControlPlane.Application.Infrastructure;
using Microsoft.Extensions.Options;

namespace Event.ControlPlane.Infrastructure.Provisioning;

internal sealed class ControlPlaneRegistrationEndpoint(IOptions<EventStackOptions> options)
    : IControlPlaneRegistrationEndpoint
{
    public Uri BaseUri { get; } = new(
        options.Value.ControlPlanePublicUrl,
        UriKind.Absolute);
}
