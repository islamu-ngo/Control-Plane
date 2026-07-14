// ABOUTME: Verifies typed partner-machine authorization fails closed on actor, scope, and binding errors.
// ABOUTME: Proves human authority cannot substitute for partner automation authority in Application requests.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class PartnerMachineAuthorizationTests
{
    private static readonly Guid PartnerAccountId =
        Guid.Parse("01980e90-4a80-7000-8000-000000000001");

    [Test]
    public async Task ValidBoundMachineWithRequiredScope_IsAllowed()
    {
        var decision = await AuthorizeAsync(new TestActor(
            CurrentActorKind.PartnerMachine,
            PartnerAccountId,
            Scopes(PartnerMachineScopes.OnboardingCreate)));

        await Assert.That(decision.IsAllowed).IsTrue();
    }

    [Test]
    public async Task MissingOrWrongScope_IsDenied()
    {
        var missing = await AuthorizeAsync(new TestActor(
            CurrentActorKind.PartnerMachine,
            PartnerAccountId,
            Scopes()));
        var wrong = await AuthorizeAsync(new TestActor(
            CurrentActorKind.PartnerMachine,
            PartnerAccountId,
            Scopes(PartnerMachineScopes.OnboardingRead)));

        await Assert.That(missing.Error!.Code).IsEqualTo("partner_machine_scope_required");
        await Assert.That(wrong.Error!.Code).IsEqualTo("partner_machine_scope_required");
    }

    [Test]
    public async Task MissingOrNonVersionSevenPartnerBinding_IsDenied()
    {
        var missing = await AuthorizeAsync(new TestActor(
            CurrentActorKind.PartnerMachine,
            null,
            Scopes(PartnerMachineScopes.OnboardingCreate)));
        var invalid = await AuthorizeAsync(new TestActor(
            CurrentActorKind.PartnerMachine,
            Guid.NewGuid(),
            Scopes(PartnerMachineScopes.OnboardingCreate)));

        await Assert.That(missing.Error!.Code).IsEqualTo("partner_account_binding_required");
        await Assert.That(invalid.Error!.Code).IsEqualTo("partner_account_binding_required");
    }

    [Test]
    public async Task HumanOperatorWithMachineScopeAndBinding_IsDenied()
    {
        var decision = await AuthorizeAsync(new TestActor(
            CurrentActorKind.HumanOperator,
            PartnerAccountId,
            Scopes(PartnerMachineScopes.OnboardingCreate)));

        await Assert.That(decision.Error!.Code).IsEqualTo("partner_machine_authority_required");
    }

    [Test]
    public async Task PermissionMapping_UsesTheFourPublishedScopeNames()
    {
        var scopes = Enum.GetValues<PartnerMachinePermission>()
            .Select(PartnerMachineScopes.For)
            .ToArray();

        await Assert.That(scopes).IsEquivalentTo(
            [
                "control-plane.onboarding.create",
                "control-plane.onboarding.read",
                "control-plane.onboarding.cancel",
                "control-plane.customers.create"
            ]);
    }

    private static Task<AuthorizationDecision> AuthorizeAsync(ICurrentActor actor) =>
        new PartnerMachineRequestAuthorizer<CreateOnboardingRequest>().AuthorizeAsync(
            new CreateOnboardingRequest(),
            actor,
            CancellationToken.None);

    private static IReadOnlySet<string> Scopes(params string[] values) =>
        new HashSet<string>(values, StringComparer.Ordinal);

    private sealed record CreateOnboardingRequest : IPartnerMachineAuthorizedRequest
    {
        public static PartnerMachinePermission RequiredPermission =>
            PartnerMachinePermission.OnboardingCreate;
    }

    private sealed class TestActor(
        CurrentActorKind kind,
        Guid? partnerAccountId,
        IReadOnlySet<string> scopes) : ICurrentActor
    {
        public bool IsAuthenticated => true;
        public CurrentActorKind Kind => kind;
        public string Subject => "machine-subject";
        public Guid? PartnerAccountId => partnerAccountId;
        public IReadOnlySet<string> Roles => new HashSet<string>(StringComparer.Ordinal);
        public IReadOnlySet<string> Scopes => scopes;
        public Guid? SupportGrantId => null;
    }
}
