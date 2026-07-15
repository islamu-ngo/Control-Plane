// ABOUTME: Verifies bounded principal and owner-scoped resource fact mapping for Cerbos checks.
// ABOUTME: Preserves not-found semantics before policy evaluation and prevents contributors from deciding.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Features.Customers;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Features.Operators;
using Event.ControlPlane.Domain.Accounts;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class CerbosAuthorizationContextTests
{
    [Test]
    public async Task PrincipalMapping_NormalizesEnrichedHumanAttributes()
    {
        Guid operatorId = Guid.CreateVersion7();
        Guid partnerId = Guid.CreateVersion7();
        Guid supportGrantId = Guid.CreateVersion7();
        var actor = new TestActor(
            "keycloak-subject",
            operatorId,
            OperatorAccountStatus.Active,
            partnerId,
            supportGrantId,
            new HashSet<string>(["SupportEngineer", "Auditor"], StringComparer.Ordinal),
            new HashSet<string>(["control-plane.operator", "openid"], StringComparer.Ordinal));
        var entry = Entry<GetManagedEventInstanceQuery>();

        CerbosPrincipal principal = CerbosAuthorizationContextMapper.MapPrincipal(entry, actor);

        await Assert.That(principal.Id).IsEqualTo("keycloak-subject");
        await Assert.That(principal.Roles).IsEquivalentTo(["Auditor", "SupportEngineer"]);
        await Assert.That(principal.Attributes.Booleans["authenticated"]).IsTrue();
        await Assert.That(principal.Attributes.Strings["subject"]).IsEqualTo("keycloak-subject");
        await Assert.That(principal.Attributes.Strings["operator_account_id"])
            .IsEqualTo(operatorId.ToString("D"));
        await Assert.That(principal.Attributes.Strings["operator_status"]).IsEqualTo("active");
        await Assert.That(principal.Attributes.Strings["partner_account_id"])
            .IsEqualTo(partnerId.ToString("D"));
        await Assert.That(principal.Attributes.Strings["support_grant_id"])
            .IsEqualTo(supportGrantId.ToString("D"));
        await Assert.That(principal.Attributes.StringLists["scopes"])
            .IsEquivalentTo(["control-plane.operator", "openid"]);
    }

    [Test]
    public async Task ResourceMapping_EmitsExplicitIdentityOwnershipAndStatus()
    {
        Guid resourceId = Guid.CreateVersion7();
        Guid partnerId = Guid.CreateVersion7();
        Guid customerId = Guid.CreateVersion7();
        var entry = Entry<GetManagedEventInstanceQuery>();
        var facts = new CerbosResourceFacts(
            resourceId,
            partnerId,
            customerId,
            "Active");

        CerbosResource resource = CerbosAuthorizationContextMapper.MapResource(entry, facts);

        await Assert.That(resource.Kind).IsEqualTo("managed_event_instance");
        await Assert.That(resource.Id).IsEqualTo(resourceId.ToString("D"));
        await Assert.That(resource.Attributes.Strings["resource_id"])
            .IsEqualTo(resourceId.ToString("D"));
        await Assert.That(resource.Attributes.Strings["partner_account_id"])
            .IsEqualTo(partnerId.ToString("D"));
        await Assert.That(resource.Attributes.Strings["customer_account_id"])
            .IsEqualTo(customerId.ToString("D"));
        await Assert.That(resource.Attributes.Strings["status"]).IsEqualTo("active");
    }

    [Test]
    public async Task MissingOrWrongOwnerFacts_ReturnNotFoundBeforePolicyEvaluation()
    {
        var request = new GetManagedEventInstanceQuery(Guid.CreateVersion7());
        var contributor = new MissingContributor();

        CerbosResourceContextResult result = await CerbosAuthorizationContextMapper.LoadResourceAsync(
            Entry<GetManagedEventInstanceQuery>(),
            request,
            contributor,
            CancellationToken.None);

        await Assert.That(contributor.CallCount).IsEqualTo(1);
        await Assert.That(result.IsFound).IsFalse();
        await Assert.That(result.Resource).IsNull();
    }

    [Test]
    public async Task NonOperatorClassifications_MapOneStablePolicyRole()
    {
        var partner = new TestActor(
            "partner-client",
            Guid.CreateVersion7(),
            OperatorAccountStatus.Active,
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            new HashSet<string>(StringComparer.Ordinal),
            new HashSet<string>(["control-plane.customers.create"], StringComparer.Ordinal),
            CurrentActorKind.PartnerMachine);
        var enrollment = new TestActor(
            "pending-human",
            Guid.CreateVersion7(),
            OperatorAccountStatus.Pending,
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            new HashSet<string>(StringComparer.Ordinal),
            new HashSet<string>(["control-plane.operator"], StringComparer.Ordinal));

        CerbosPrincipal partnerPrincipal = CerbosAuthorizationContextMapper.MapPrincipal(
            Entry<CreatePartnerCustomerAccountCommand>(),
            partner);
        CerbosPrincipal enrollmentPrincipal = CerbosAuthorizationContextMapper.MapPrincipal(
            Entry<GetCurrentOperatorQuery>(),
            enrollment);
        CerbosPrincipal registrationPrincipal = CerbosAuthorizationContextMapper.MapPrincipal(
            Entry<CompleteManagedInstanceRegistrationCommand>(),
            partner);
        CerbosPrincipal bootstrapPrincipal = CerbosAuthorizationContextMapper.MapPrincipal(
            ControlPlaneAuthorizationCatalog.Entries.Single(entry => entry.Operation == "initialization.read"),
            enrollment);

        await Assert.That(partnerPrincipal.Roles).IsEquivalentTo(["PartnerMachine"]);
        await Assert.That(enrollmentPrincipal.Roles).IsEquivalentTo(["OperatorEnrollment"]);
        await Assert.That(registrationPrincipal.Roles).IsEquivalentTo(["RegistrationChallenge"]);
        await Assert.That(bootstrapPrincipal.Roles).IsEquivalentTo(["BootstrapHuman"]);
    }

    private static ControlPlaneAuthorizationCatalogEntry Entry<TRequest>() =>
        ControlPlaneAuthorizationCatalog.Entries.Single(entry => entry.RequestType == typeof(TRequest));

    private sealed class MissingContributor : IAuthorizationResourceFactsContributor<GetManagedEventInstanceQuery>
    {
        public int CallCount { get; private set; }

        public Task<CerbosResourceFacts?> LoadAsync(
            GetManagedEventInstanceQuery request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CallCount++;
            return Task.FromResult<CerbosResourceFacts?>(null);
        }
    }

    private sealed class TestActor(
        string subject,
        Guid operatorAccountId,
        OperatorAccountStatus operatorStatus,
        Guid partnerAccountId,
        Guid supportGrantId,
        IReadOnlySet<string> roles,
        IReadOnlySet<string> scopes,
        CurrentActorKind kind = CurrentActorKind.HumanOperator) : ICurrentActor
    {
        public bool IsAuthenticated => true;
        public CurrentActorKind Kind => kind;
        public string? Subject => subject;
        public Guid? PartnerAccountId => partnerAccountId;
        public IReadOnlySet<string> Roles => roles;
        public IReadOnlySet<string> Scopes => scopes;
        public Guid? SupportGrantId => supportGrantId;
        public Guid? OperatorAccountId => operatorAccountId;
        public OperatorAccountStatus? OperatorStatus => operatorStatus;
    }
}
