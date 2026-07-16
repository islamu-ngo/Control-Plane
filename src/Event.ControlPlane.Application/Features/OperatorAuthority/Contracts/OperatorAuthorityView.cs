// ABOUTME: Defines the normalized server-verified authority projection for a human operator.
// ABOUTME: Exposes no identity-provider payloads, bearer tokens, or transport-specific state.

namespace Event.ControlPlane.Application.Features.OperatorAuthority;

public sealed record OperatorAuthorityView(
    bool IsInstanceAdmin,
    IReadOnlyList<Guid> AdminTenantIds,
    IReadOnlyList<Guid> AdminOrganizationIds);
