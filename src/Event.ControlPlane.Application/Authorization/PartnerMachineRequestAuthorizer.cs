// ABOUTME: Authorizes partner automation requests from a trusted machine actor and partner binding.
// ABOUTME: Maps typed permissions to the exact Keycloak scopes without accepting caller-selected scope names.

using Event.ControlPlane.Application.Abstractions;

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

public static class PartnerMachineAuthorization
{
    public static bool HasPermission(
        ICurrentActor actor,
        PartnerMachinePermission permission) =>
        actor.IsAuthenticated
        && actor.Kind == CurrentActorKind.PartnerMachine
        && !string.IsNullOrWhiteSpace(actor.Subject)
        && actor.PartnerAccountId is { Version: 7 }
        && actor.Scopes.Contains(PartnerMachineScopes.For(permission));
}

public sealed class PartnerMachineRequestAuthorizer<TRequest> : IRequestAuthorizer<TRequest>
    where TRequest : IPartnerMachineAuthorizedRequest
{
    public Task<AuthorizationDecision> AuthorizeAsync(
        TRequest request,
        ICurrentActor actor,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!actor.IsAuthenticated
            || actor.Kind != CurrentActorKind.PartnerMachine
            || string.IsNullOrWhiteSpace(actor.Subject))
        {
            return Task.FromResult(AuthorizationDecision.Deny(
                "partner_machine_authority_required",
                "Partner machine authority is required."));
        }

        if (actor.PartnerAccountId is not { Version: 7 })
        {
            return Task.FromResult(AuthorizationDecision.Deny(
                "partner_account_binding_required",
                "A trusted partner account binding is required."));
        }

        return Task.FromResult(
            PartnerMachineAuthorization.HasPermission(actor, TRequest.RequiredPermission)
                ? AuthorizationDecision.Allow()
                : AuthorizationDecision.Deny(
                    "partner_machine_scope_required",
                    "The required partner machine scope is missing."));
    }
}
