// ABOUTME: Holds the secret references required by a customer provisioning profile.
// ABOUTME: Validates reference syntax while excluding raw credentials and provider-specific secret access.

using Event.ControlPlane.Domain.Deployments;

namespace Event.ControlPlane.Domain.Onboarding;

public sealed record CustomerProvisioningSecretReferences
{
    private CustomerProvisioningSecretReferences()
    {
        DatabaseCredentials = null!;
        SetupToken = null!;
        KeycloakClientSecret = null!;
    }

    private CustomerProvisioningSecretReferences(
        string databaseCredentials,
        string setupToken,
        string keycloakClientSecret,
        string? keycloakAdmin,
        string? keycloakDatabase,
        string? objectStorage,
        string? smtp,
        string? redis,
        string? authorization)
    {
        DatabaseCredentials = SpecificationGuard.SecretReference(
            databaseCredentials,
            nameof(databaseCredentials));
        SetupToken = SpecificationGuard.SecretReference(setupToken, nameof(setupToken));
        KeycloakClientSecret = SpecificationGuard.SecretReference(
            keycloakClientSecret,
            nameof(keycloakClientSecret));
        KeycloakAdmin = SpecificationGuard.OptionalSecretReference(keycloakAdmin, nameof(keycloakAdmin));
        KeycloakDatabase = SpecificationGuard.OptionalSecretReference(
            keycloakDatabase,
            nameof(keycloakDatabase));
        ObjectStorage = SpecificationGuard.OptionalSecretReference(objectStorage, nameof(objectStorage));
        Smtp = SpecificationGuard.OptionalSecretReference(smtp, nameof(smtp));
        Redis = SpecificationGuard.OptionalSecretReference(redis, nameof(redis));
        Authorization = SpecificationGuard.OptionalSecretReference(authorization, nameof(authorization));
    }

    public string DatabaseCredentials { get; }
    public string SetupToken { get; }
    public string KeycloakClientSecret { get; }
    public string? KeycloakAdmin { get; }
    public string? KeycloakDatabase { get; }
    public string? ObjectStorage { get; }
    public string? Smtp { get; }
    public string? Redis { get; }
    public string? Authorization { get; }

    public static CustomerProvisioningSecretReferences Create(
        string databaseCredentials,
        string setupToken,
        string keycloakClientSecret,
        string? keycloakAdmin,
        string? keycloakDatabase,
        string? objectStorage,
        string? smtp,
        string? redis,
        string? authorization) =>
        new(
            databaseCredentials,
            setupToken,
            keycloakClientSecret,
            keycloakAdmin,
            keycloakDatabase,
            objectStorage,
            smtp,
            redis,
            authorization);
}
