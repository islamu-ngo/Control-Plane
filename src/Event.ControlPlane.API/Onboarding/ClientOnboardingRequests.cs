// ABOUTME: Defines the strict partner-machine JSON requests accepted by client onboarding MVC actions.
// ABOUTME: Rejects unmapped input while preserving fulfillment, placement, preview, and administrator axes.

using System.Text.Json.Serialization;
using Event.ControlPlane.Application.Features.Onboarding;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Onboarding;

namespace Event.ControlPlane.API.Onboarding;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ClientOnboardingRequest
{
    public required Guid CustomerAccountId { get; init; }
    public required string ExternalSource { get; init; }
    public required string ExternalReference { get; init; }
    public required long ProfileRevision { get; init; }
    public required string ExpectedProfileHash { get; init; }
    public required ClientFulfillmentMode FulfillmentMode { get; init; }
    public EventDeploymentMode EventDeploymentMode { get; init; } = EventDeploymentMode.SingleTenant;
    public required InfrastructurePlacement? InfrastructurePlacement { get; init; }
    public required Guid? TargetManagedInstanceId { get; init; }
    public ClientTenantProvisioningRequest? Tenant { get; init; }
    public Guid? PreviewId { get; init; }
    public string? ExpectedPreviewHash { get; init; }
    public Guid? DedicatedDeploymentId { get; init; }

    public ClientOnboardingRequestInput ToInput() =>
        new(
            CustomerAccountId,
            ExternalSource,
            ExternalReference,
            ProfileRevision,
            ExpectedProfileHash,
            FulfillmentMode,
            EventDeploymentMode,
            InfrastructurePlacement,
            TargetManagedInstanceId,
            Tenant?.ToInput(),
            PreviewId,
            ExpectedPreviewHash,
            DedicatedDeploymentId);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ClientTenantProvisioningRequest
{
    public required string TenantName { get; init; }
    public required string TenantSlug { get; init; }
    public required ClientTenantAdministratorRequest? Administrator { get; init; }

    public ClientTenantProvisioningInput ToInput() =>
        new(TenantName, TenantSlug, Administrator?.ToInput());
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ClientTenantAdministratorRequest
{
    public ClientTenantExternalIdentityRequest? ExternalIdentity { get; init; }
    public ClientTenantAdministratorInvitationRequest? Invitation { get; init; }

    public EventTenantAdministrator ToInput() =>
        new(ExternalIdentity?.ToInput(), Invitation?.ToInput());
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ClientTenantExternalIdentityRequest
{
    public required string IdentityProvider { get; init; }
    public required string Subject { get; init; }
    public required string Email { get; init; }
    public required string FirstName { get; init; }
    public required string LastName { get; init; }
    public string? DisplayName { get; init; }
    public bool EmailVerified { get; init; }

    public EventTenantExternalIdentity ToInput() =>
        new(IdentityProvider, Subject, Email, FirstName, LastName, DisplayName, EmailVerified);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ClientTenantAdministratorInvitationRequest
{
    public required string Email { get; init; }
    public required string FirstName { get; init; }
    public required string LastName { get; init; }
    public string? DisplayName { get; init; }

    public EventTenantAdministratorInvitation ToInput() =>
        new(Email, FirstName, LastName, DisplayName);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreatePartnerCustomerAccountRequest
{
    public required string DisplayName { get; init; }
    public string? ExternalReference { get; init; }
    public string? CommercialAttributionReference { get; init; }
}
