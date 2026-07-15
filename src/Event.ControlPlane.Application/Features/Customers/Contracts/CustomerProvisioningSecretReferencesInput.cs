// ABOUTME: Defines opaque secret-reference inputs used by dedicated provisioning.
// ABOUTME: Carries references only and never accepts or returns resolved secret material.

namespace Event.ControlPlane.Application.Features.Customers;

public sealed record CustomerProvisioningSecretReferencesInput(
    string DatabaseCredentials,
    string SetupToken,
    string KeycloakClientSecret,
    string? KeycloakAdmin,
    string? KeycloakDatabase,
    string? ObjectStorage,
    string? Smtp,
    string? Redis,
    string? Authorization);
