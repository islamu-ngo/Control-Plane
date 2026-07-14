// ABOUTME: Carries an opaque connector reference and approved origin on generated Coolify requests.
// ABOUTME: Lets the auth handler resolve credentials only after enforcing the exact API boundary.

using Event.ControlPlane.Application.Security;

namespace Event.ControlPlane.Infrastructure.Coolify;

internal sealed record CoolifyRequestContext(
    ConnectorCredentialReference CredentialReference,
    Uri Origin)
{
    public static readonly HttpRequestOptionsKey<CoolifyRequestContext> Key =
        new("Event.ControlPlane.Coolify.RequestContext");
}
