// ABOUTME: Defines the closed storage modes available to customer provisioning profiles.
// ABOUTME: Distinguishes managed and external storage choices without infrastructure configuration.

namespace Event.ControlPlane.Domain.Onboarding;

public enum CustomerProvisioningStorageMode
{
    LocalPersistent,
    ManagedMinio,
    ExternalS3Compatible,
    S3Compatible
}
