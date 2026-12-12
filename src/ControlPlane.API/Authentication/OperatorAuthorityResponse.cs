// ABOUTME: Defines the normalized operator authority payload consumed by the server-side host.
// ABOUTME: Excludes raw identity-provider claims, bearer tokens, and provider responses.

namespace ControlPlane.API.Authentication;

public sealed record OperatorAuthorityResponse(
    bool IsInstanceAdmin,
    IReadOnlyList<Guid> AdminTenantIds,
    IReadOnlyList<Guid> AdminOrganizationIds);
