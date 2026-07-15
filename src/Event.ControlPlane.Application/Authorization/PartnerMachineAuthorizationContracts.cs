// ABOUTME: Defines typed partner-machine permissions and their fixed Keycloak scope names.
// ABOUTME: Marks partner automation requests without making local authorization decisions.

namespace Event.ControlPlane.Application.Authorization;

public enum PartnerMachinePermission
{
    OnboardingCreate,
    OnboardingRead,
    OnboardingCancel,
    CustomersCreate
}

public static class PartnerMachineScopes
{
    public const string OnboardingCreate = "control-plane.onboarding.create";
    public const string OnboardingRead = "control-plane.onboarding.read";
    public const string OnboardingCancel = "control-plane.onboarding.cancel";
    public const string CustomersCreate = "control-plane.customers.create";

    public static string For(PartnerMachinePermission permission) => permission switch
    {
        PartnerMachinePermission.OnboardingCreate => OnboardingCreate,
        PartnerMachinePermission.OnboardingRead => OnboardingRead,
        PartnerMachinePermission.OnboardingCancel => OnboardingCancel,
        PartnerMachinePermission.CustomersCreate => CustomersCreate,
        _ => throw new ArgumentOutOfRangeException(nameof(permission))
    };
}

public interface IPartnerMachineAuthorizedRequest : IAuthorizedRequest
{
    static abstract PartnerMachinePermission RequiredPermission { get; }
}
