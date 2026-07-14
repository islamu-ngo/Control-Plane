// ABOUTME: Defines the host-neutral tenant creation payload used by shared control-plane UI.
// ABOUTME: Carries operator-entered name, slug, and optional current-user tenant-admin assignment.

namespace Event.ControlPlane.Client.Contracts;

public sealed record ControlPlaneTenantCreateRequest(
    string FullName,
    string Slug,
    bool AssignCurrentUserAsTenantAdmin = false);
