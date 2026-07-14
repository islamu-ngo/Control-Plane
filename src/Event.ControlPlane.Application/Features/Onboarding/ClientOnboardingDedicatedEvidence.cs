// ABOUTME: Canonicalizes non-secret dedicated-onboarding capability evidence shared by preview and execution.
// ABOUTME: Compares approved customer deployment choices without accepting caller-supplied provider values.

using System.Buffers;
using System.Security.Cryptography;
using System.Text.Json;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Onboarding;

namespace Event.ControlPlane.Application.Features.Onboarding;

public static class ClientOnboardingDedicatedEvidence
{
    public static string ComputeCapabilityHash(InfrastructureConnection connection)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("connectionId", connection.Id);
            writer.WriteString("status", connection.Status.ToString());
            writer.WriteString("providerVersion", connection.ProviderVersion);
            writer.WriteNumber("snapshotVersion", connection.CapabilitySnapshotVersion!.Value);
            writer.WriteString("snapshotObservedAt", connection.CapabilitySnapshotObservedAt!.Value);
            writer.WriteString("connectionUpdatedAt", connection.UpdatedAt);
            writer.WriteStartArray("declaredPermissions");
            foreach (var permission in connection.DeclaredTokenPermissions.Order())
            {
                writer.WriteStringValue(permission.ToString());
            }

            writer.WriteEndArray();
            writer.WriteStartArray("capabilities");
            foreach (var capability in connection.Capabilities.Order(StringComparer.Ordinal))
            {
                writer.WriteStringValue(capability);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Convert.ToHexString(SHA256.HashData(buffer.WrittenSpan)).ToLowerInvariant();
    }

    public static bool MatchesProfile(
        CustomerProvisioningProfile profile,
        EventDeploymentSpecification specification)
    {
        var profileSecrets = profile.Secrets;
        var specificationSecrets = specification.Secrets;
        var expectedStorageMode = profile.StorageMode == CustomerProvisioningStorageMode.LocalPersistent
            ? EventStorageMode.LocalPersistent
            : EventStorageMode.S3Compatible;
        return profile.FulfillmentMode == ClientFulfillmentMode.DedicatedInstance
            && profile.EventDeploymentMode == EventDeploymentMode.SingleTenant
            && specification.EventDeploymentMode == EventDeploymentMode.SingleTenant
            && profile.InfrastructurePlacement == specification.InfrastructurePlacement
            && profile.ReleaseChannel == specification.ReleaseChannel
            && string.Equals(profile.EventVersion, specification.EventVersion, StringComparison.Ordinal)
            && profile.ResourceProfile == specification.ResourceProfile
            && profile.KeycloakMode == specification.Identity.Mode
            && specification.Storage.Mode == expectedStorageMode
            && profile.EmailMode == specification.Email.Mode
            && profile.BackupProfile == specification.BackupProfile
            && profile.Domains == specification.Domains
            && profileSecrets is not null
            && string.Equals(profileSecrets.DatabaseCredentials, specificationSecrets.DatabaseCredentials, StringComparison.Ordinal)
            && string.Equals(profileSecrets.SetupToken, specificationSecrets.SetupToken, StringComparison.Ordinal)
            && string.Equals(profileSecrets.KeycloakClientSecret, specificationSecrets.KeycloakClientSecret, StringComparison.Ordinal)
            && string.Equals(profileSecrets.KeycloakAdmin, specificationSecrets.KeycloakAdmin, StringComparison.Ordinal)
            && string.Equals(profileSecrets.KeycloakDatabase, specificationSecrets.KeycloakDatabase, StringComparison.Ordinal)
            && string.Equals(profileSecrets.ObjectStorage, specificationSecrets.ObjectStorage, StringComparison.Ordinal)
            && string.Equals(profileSecrets.Smtp, specificationSecrets.Smtp, StringComparison.Ordinal)
            && string.Equals(profileSecrets.Redis, specificationSecrets.Redis, StringComparison.Ordinal);
    }
}
