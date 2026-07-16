// ABOUTME: Defines the bounded request body for Development-only partner bootstrap.
// ABOUTME: Keeps the existing generated-client and JSON contract unchanged.

namespace Event.ControlPlane.API.Partners;

public sealed record BootstrapPartnerAccountRequest(string DisplayName);
