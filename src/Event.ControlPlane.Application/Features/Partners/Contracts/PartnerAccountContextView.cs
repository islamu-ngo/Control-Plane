// ABOUTME: Defines the optional active-partner context returned during bootstrap discovery.
// ABOUTME: Preserves the existing nullable partner projection contract.

namespace Event.ControlPlane.Application.Features.Partners;

public sealed record PartnerAccountContextView(PartnerAccountView? Partner);
