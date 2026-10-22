// ABOUTME: Refuses Event mutations until a source, schema, immutable image and migration lineage are proven together.
// ABOUTME: Keeps preview, admission and queued execution on the same fail-closed support decision.

using Event.ControlPlane.Application.Common;

namespace Event.ControlPlane.Application.Features.Deployments;

internal static class EventCompatibilityPolicy
{
    // No release tuple has the required runtime evidence; a version label alone is not support.
    internal static ApplicationError? Evaluate() => new(
        "event_compatibility_unproven",
        ApplicationErrorCategory.Conflict,
        "Event provisioning and redeploy are unavailable until source, management schema, immutable image, "
        + "migration lineage and required runtime checks are verified together.");
}
