// ABOUTME: Defines internal context and evaluated-preview records used by the onboarding handler.
// ABOUTME: Keeps onboarding orchestration inputs grouped without changing their domain or view contracts.

using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Onboarding;

namespace Event.ControlPlane.Application.Features.Onboarding;

internal sealed record ClientOnboardingCreateContext(
    PartnerAccount Partner,
    CustomerAccount Customer,
    CustomerProvisioningProfileRevision ProfileRevision,
    ClientFulfillmentSelection Fulfillment,
    ManagedEventInstance? TargetInstance);

internal sealed record ClientOnboardingOrderContext(
    PartnerAccount Partner,
    CustomerAccount Customer,
    CustomerProvisioningProfileRevision ProfileRevision,
    ClientOnboardingOrder Order);

internal sealed record ClientOnboardingEvaluatedTenantPreview(
    ClientOnboardingTenantPreview Preview,
    ClientOnboardingPreviewView View);

internal sealed record ClientOnboardingEvaluatedDedicatedPreview(
    ClientOnboardingDedicatedPreview Preview,
    ClientOnboardingPreviewView View);
