// ABOUTME: Defines public, tenant, and optional admin domain inputs for provisioning.
// ABOUTME: Preserves the existing strongly typed public base URI contract.

namespace Event.ControlPlane.Application.Features.Customers;

public sealed record CustomerProvisioningDomainsInput(
    Uri PublicBaseUri,
    string TenantHostname,
    string? AdminHostname);
