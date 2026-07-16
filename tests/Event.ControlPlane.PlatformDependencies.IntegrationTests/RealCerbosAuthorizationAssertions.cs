// ABOUTME: Exercises the production Cerbos client against the digest-pinned private policy bundle.
// ABOUTME: Proves role, relation, ownership, outage, and same-process recovery behavior without a fake PDP.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Features.Customers;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Infrastructure.Authorization;
using Event.ControlPlane.Persistence;
using Event.ControlPlane.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Event.ControlPlane.PlatformDependencies.IntegrationTests;

internal static class RealCerbosAuthorizationAssertions
{
    private static readonly Guid OperatorId = Guid.CreateVersion7();
    private static readonly Guid ResourceId = Guid.CreateVersion7();
    private static readonly Guid PendingOperatorId = Guid.CreateVersion7();
    private static readonly Guid DisabledOperatorId = Guid.CreateVersion7();
    private static readonly Guid PartnerId = Guid.CreateVersion7();
    private static readonly Guid OtherPartnerId = Guid.CreateVersion7();
    private static readonly Guid CustomerId = Guid.CreateVersion7();
    private static readonly Guid SupportGrantId = Guid.CreateVersion7();
    private static readonly string[] PartnerScopes =
    [
        "control-plane.customers.create",
        "control-plane.onboarding.create",
        "control-plane.onboarding.read",
        "control-plane.onboarding.cancel"
    ];

    internal static async Task AssertAsync(RealKeycloakFixture platform)
    {
        var client = new CerbosDecisionClient(
            Options.Create(new CerbosOptions
            {
                Endpoint = platform.CerbosEndpoint.AbsoluteUri,
                PolicyBundleVersion = "20260715_1",
                RequestTimeout = TimeSpan.FromSeconds(1),
                MaximumBatchSize = 100
            }),
            NullLogger<CerbosDecisionClient>.Instance);
        ControlPlaneAuthorizationCatalogEntry[] mutations = ControlPlaneAuthorizationCatalog.Entries
            .Where(entry => entry.MutationRelation is not null)
            .ToArray();

        await Assert.That(mutations).IsNotEmpty();
        foreach (IGrouping<ControlPlaneAuthorizationClassification, ControlPlaneAuthorizationCatalogEntry> group
                 in mutations.GroupBy(entry => entry.Classification))
        {
            CerbosBatchDecisionResult allowed = await client.CheckBatchAsync(
                Batch(AllowPrincipal(group.Key), group),
                CancellationToken.None);
            string[] deniedOperations = allowed.Decisions
                .Where(decision => decision.Outcome != CerbosDecisionOutcome.Allow)
                .Select(decision => decision.CorrelationId)
                .ToArray();
            await Assert.That(deniedOperations).IsEmpty();
        }

        CerbosBatchDecisionResult denied = await client.CheckBatchAsync(
            Batch(Human("Auditor"), mutations),
            CancellationToken.None);
        await Assert.That(denied.Decisions.All(decision => decision.Outcome == CerbosDecisionOutcome.Deny))
            .IsTrue();

        var stalePolicyClient = new CerbosDecisionClient(
            Options.Create(new CerbosOptions
            {
                Endpoint = platform.CerbosEndpoint.AbsoluteUri,
                PolicyBundleVersion = "stale_policy_version",
                RequestTimeout = TimeSpan.FromSeconds(1),
                MaximumBatchSize = 100
            }),
            NullLogger<CerbosDecisionClient>.Instance);
        CerbosDecisionResult stalePolicy = await stalePolicyClient.CheckAsync(
            Check(Human("Owner"), Entry("customer_account", "update")),
            CancellationToken.None);
        await Assert.That(stalePolicy.Outcome).IsEqualTo(CerbosDecisionOutcome.Deny);

        await AssertRoleBoundariesAsync(client);
        await AssertCrossOwnerReturnsNotFoundAsync(platform.DatabaseConnectionString);
        await AssertOutageAndRecoveryAsync(platform, client);
    }

    private static async Task AssertRoleBoundariesAsync(ICerbosDecisionClient client)
    {
        await AssertOutcomeAsync(client, Human("Administrator"), Entry("customer_account", "update"),
            CerbosDecisionOutcome.Allow);
        await AssertOutcomeAsync(client, Human("Administrator"), Entry("operator_account", "disable"),
            CerbosDecisionOutcome.Deny);
        await AssertOutcomeAsync(client, Human("OperationsEngineer"), Entry("managed_event_instance", "restart"),
            CerbosDecisionOutcome.Allow);
        await AssertOutcomeAsync(client, Human("OperationsEngineer"),
            Entry("managed_event_instance", "issue_registration_challenge"), CerbosDecisionOutcome.Deny);
        await AssertOutcomeAsync(client, Human("Auditor"), Entry("customer_account", "read"),
            CerbosDecisionOutcome.Allow);
        await AssertOutcomeAsync(client, Human("Auditor"), Entry("customer_account", "update"),
            CerbosDecisionOutcome.Deny);
        await AssertOutcomeAsync(client, Human("Owner", "disabled"), Entry("customer_account", "read"),
            CerbosDecisionOutcome.Deny);

        ControlPlaneAuthorizationCatalogEntry supportEntry = Entry("managed_event_instance", "refresh_status");
        await AssertOutcomeAsync(client, Human("SupportEngineer", supportGrantId: SupportGrantId, partnerId: PartnerId),
            supportEntry, CerbosDecisionOutcome.Allow);
        await AssertOutcomeAsync(client, Human("SupportEngineer", supportGrantId: SupportGrantId, partnerId: OtherPartnerId),
            supportEntry, CerbosDecisionOutcome.Deny);
        await AssertOutcomeAsync(client, Human("SupportEngineer", partnerId: PartnerId), supportEntry,
            CerbosDecisionOutcome.Deny);
        await AssertOutcomeAsync(client, Human("SupportEngineer", partnerId: PartnerId), supportEntry,
            CerbosDecisionOutcome.Deny);

        ControlPlaneAuthorizationCatalogEntry enrollment = Entry("operator_account", "read_self");
        await AssertOutcomeAsync(client, Enrollment(), enrollment, CerbosDecisionOutcome.Allow);
        await AssertOutcomeAsync(client, Enrollment(), Entry("operator_account", "activate"),
            CerbosDecisionOutcome.Deny);
        await AssertOutcomeAsync(client, Registration(), Entry("managed_instance_registration", "complete_registration"),
            CerbosDecisionOutcome.Allow);
        await AssertOutcomeAsync(client, Bootstrap(), Entry("control_plane_initialization", "issue_proof"),
            CerbosDecisionOutcome.Allow);
    }

    private static async Task AssertCrossOwnerReturnsNotFoundAsync(string connectionString)
    {
        await using var context = new ControlPlaneDbContext(
            new DbContextOptionsBuilder<ControlPlaneDbContext>()
                .UseNpgsql(connectionString)
                .UseSnakeCaseNamingConvention()
                .Options);
        await context.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE partner_accounts (
                id uuid PRIMARY KEY,
                display_name varchar(200) NOT NULL,
                status varchar(20) NOT NULL,
                revision bigint NOT NULL,
                capacity_maximum_active_customers integer NOT NULL,
                capacity_maximum_managed_instances_per_customer integer NOT NULL,
                capacity_maximum_active_operations integer NOT NULL,
                capacity_maximum_active_onboarding_per_customer integer NOT NULL,
                capacity_maximum_provider_profiles_per_customer integer NOT NULL,
                capacity_maximum_active_operations_per_deployment integer NOT NULL,
                created_at timestamptz NOT NULL,
                updated_at timestamptz NOT NULL
            );
            CREATE TABLE customer_accounts (
                id uuid PRIMARY KEY,
                partner_account_id uuid NOT NULL REFERENCES partner_accounts(id),
                display_name varchar(200) NOT NULL,
                external_reference varchar(100) NULL,
                commercial_attribution_reference varchar(100) NULL,
                status varchar(20) NOT NULL,
                revision bigint NOT NULL,
                created_at timestamptz NOT NULL,
                updated_at timestamptz NOT NULL
            );
            """);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        var actorPartner = PartnerAccount.Create(PartnerId, "Actor Partner", now);
        var otherPartner = PartnerAccount.Create(OtherPartnerId, "Other Partner", now);
        var otherCustomer = CustomerAccount.Create(
            CustomerId,
            OtherPartnerId,
            "Other Customer",
            null,
            null,
            now);
        await context.AddRangeAsync(actorPartner, otherPartner, otherCustomer);
        await context.SaveChangesAsync();

        var resolver = new AuthorizationResourceFactsResolver(
            new PartnerActor(PartnerId),
            new PartnerAccountRepository(context),
            new OperatorAccountRepository(context),
            new CustomerAccountRepository(context),
            new InfrastructureConnectionRepository(context),
            new EventDeploymentRepository(context),
            new EventDeploymentRevisionRepository(context),
            new ManagedEventInstanceRepository(context),
            new CustomerProvisioningProfileRevisionRepository(context),
            new ClientOnboardingOrderRepository(context),
            new ManagedTenantBindingRepository(context),
            new ProvisioningOperationRepository(context),
            new NullInitializationRepository(),
            new RegistrationChallengeRepository(context),
            new SupportGrantRepository(context));
        CerbosResourceFacts? facts = await resolver.LoadAsync(
            new GetCustomerAccountQuery(CustomerId),
            CancellationToken.None);

        await Assert.That(facts).IsNull();
    }

    private sealed class NullInitializationRepository : IControlPlaneInitializationRepository
    {
        public Task<ControlPlaneInitialization?> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult<ControlPlaneInitialization?>(null);

        public Task<ControlPlaneInitialization> GetForUpdateAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private static async Task AssertOutageAndRecoveryAsync(
        RealKeycloakFixture platform,
        ICerbosDecisionClient client)
    {
        ControlPlaneAuthorizationCatalogEntry entry = Entry("customer_account", "update");
        CerbosCheck check = Check(Human("Owner"), entry);
        await Assert.That((await client.CheckAsync(check, CancellationToken.None)).Outcome)
            .IsEqualTo(CerbosDecisionOutcome.Allow);

        await platform.StopCerbosAsync();
        await Assert.That((await client.CheckAsync(check, CancellationToken.None)).Outcome)
            .IsEqualTo(CerbosDecisionOutcome.Unavailable);

        await platform.StartCerbosAsync();
        CerbosDecisionOutcome recovered = CerbosDecisionOutcome.Unavailable;
        for (int attempt = 0; attempt < 10 && recovered != CerbosDecisionOutcome.Allow; attempt++)
        {
            recovered = (await client.CheckAsync(check, CancellationToken.None)).Outcome;
            if (recovered != CerbosDecisionOutcome.Allow)
            {
                await Task.Delay(250);
            }
        }

        await Assert.That(recovered).IsEqualTo(CerbosDecisionOutcome.Allow);
    }

    private static async Task AssertOutcomeAsync(
        ICerbosDecisionClient client,
        CerbosPrincipal principal,
        ControlPlaneAuthorizationCatalogEntry entry,
        CerbosDecisionOutcome expected) =>
        await Assert.That((await client.CheckAsync(Check(principal, entry), CancellationToken.None)).Outcome)
            .IsEqualTo(expected);

    private static CerbosBatchCheck Batch(
        CerbosPrincipal principal,
        IEnumerable<ControlPlaneAuthorizationCatalogEntry> entries) =>
        new(
            principal,
            entries.Select(entry => new CerbosBatchCheckItem(
                entry.Operation,
                Resource(entry),
                new CerbosAction(entry.Action))).ToArray());

    private static CerbosCheck Check(
        CerbosPrincipal principal,
        ControlPlaneAuthorizationCatalogEntry entry) =>
        new(principal, Resource(entry), new CerbosAction(entry.Action));

    private static CerbosResource Resource(ControlPlaneAuthorizationCatalogEntry entry)
    {
        Guid resourceId = ResourceIdFor(entry);
        var strings = new Dictionary<string, string>(StringComparer.Ordinal);
        if (entry.ResourceAttributes.HasFlag(ControlPlaneResourceAttributes.ResourceId))
        {
            strings["resource_id"] = resourceId.ToString("D");
        }
        if (entry.ResourceAttributes.HasFlag(ControlPlaneResourceAttributes.PartnerAccountId))
        {
            strings["partner_account_id"] = PartnerId.ToString("D");
        }
        if (entry.ResourceAttributes.HasFlag(ControlPlaneResourceAttributes.CustomerAccountId))
        {
            strings["customer_account_id"] = CustomerId.ToString("D");
        }
        if (entry.ResourceAttributes.HasFlag(ControlPlaneResourceAttributes.Status))
        {
            strings["status"] = Status(entry);
        }

        string id = entry.ResourceAttributes.HasFlag(ControlPlaneResourceAttributes.ResourceId)
            ? resourceId.ToString("D")
            : entry.ResourceAttributes.HasFlag(ControlPlaneResourceAttributes.CustomerAccountId)
                ? CustomerId.ToString("D")
                : entry.ResourceAttributes.HasFlag(ControlPlaneResourceAttributes.PartnerAccountId)
                    ? PartnerId.ToString("D")
                    : entry.ResourceKind;
        return new(entry.ResourceKind, id, Attributes(strings: strings));
    }

    private static Guid ResourceIdFor(ControlPlaneAuthorizationCatalogEntry entry) =>
        entry.ResourceKind == "operator_account"
            ? Status(entry) switch
            {
                "pending" => PendingOperatorId,
                "disabled" => DisabledOperatorId,
                _ => ResourceId
            }
            : ResourceId;

    private static string Status(ControlPlaneAuthorizationCatalogEntry entry) =>
        (entry.ResourceKind, entry.Action) switch
        {
            ("operator_account", "activate") => "pending",
            ("operator_account", "enable") => "disabled",
            ("control_plane_initialization", _) => "open",
            _ => "active"
        };

    private static CerbosPrincipal AllowPrincipal(ControlPlaneAuthorizationClassification classification) =>
        classification switch
        {
            ControlPlaneAuthorizationClassification.HumanOperator => Human("Owner"),
            ControlPlaneAuthorizationClassification.OwnerOperator => Human("Owner"),
            ControlPlaneAuthorizationClassification.PartnerMachine => PartnerMachine(),
            ControlPlaneAuthorizationClassification.RegistrationChallenge => Registration(),
            ControlPlaneAuthorizationClassification.BootstrapHuman => Bootstrap(),
            _ => throw new InvalidOperationException($"No allow principal exists for {classification}.")
        };

    private static CerbosPrincipal Human(
        string role,
        string status = "active",
        Guid? supportGrantId = null,
        Guid? partnerId = null)
    {
        var strings = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["subject"] = $"test-{role.ToLowerInvariant()}",
            ["operator_account_id"] = OperatorId.ToString("D"),
            ["operator_status"] = status
        };
        if (supportGrantId is { } grantId)
        {
            strings["support_grant_id"] = grantId.ToString("D");
        }
        if (partnerId is { } scopedPartnerId)
        {
            strings["partner_account_id"] = scopedPartnerId.ToString("D");
        }
        return new(
            strings["subject"],
            [role],
            Attributes(
                strings,
                new Dictionary<string, bool> { ["authenticated"] = true },
                new Dictionary<string, IReadOnlyList<string>>
                {
                    ["scopes"] = ["control-plane.operator"]
                }));
    }

    private static CerbosPrincipal Enrollment() =>
        new(
            "test-enrollment",
            ["OperatorEnrollment"],
            Attributes(
                new Dictionary<string, string>
                {
                    ["subject"] = "test-enrollment",
                    ["operator_account_id"] = OperatorId.ToString("D"),
                    ["operator_status"] = "pending"
                },
                new Dictionary<string, bool> { ["authenticated"] = true },
                new Dictionary<string, IReadOnlyList<string>>
                {
                    ["scopes"] = ["control-plane.operator"]
                }));

    private static CerbosPrincipal PartnerMachine() =>
        new(
            "test-partner-machine",
            ["PartnerMachine"],
            Attributes(
                new Dictionary<string, string>
                {
                    ["subject"] = "test-partner-machine",
                    ["partner_account_id"] = PartnerId.ToString("D")
                },
                new Dictionary<string, bool> { ["authenticated"] = true },
                new Dictionary<string, IReadOnlyList<string>> { ["scopes"] = PartnerScopes }));

    private static CerbosPrincipal Registration() =>
        new(
            "test-registration",
            ["RegistrationChallenge"],
            Attributes(
                new Dictionary<string, string> { ["subject"] = "test-registration" },
                new Dictionary<string, bool> { ["authenticated"] = true }));

    private static CerbosPrincipal Bootstrap() =>
        new(
            "test-bootstrap",
            ["BootstrapHuman"],
            Attributes(
                new Dictionary<string, string>
                {
                    ["subject"] = "test-bootstrap",
                    ["operator_account_id"] = OperatorId.ToString("D"),
                    ["operator_status"] = "pending"
                },
                new Dictionary<string, bool> { ["authenticated"] = true },
                new Dictionary<string, IReadOnlyList<string>>
                {
                    ["scopes"] = ["control-plane.operator"]
                }));

    private static ControlPlaneAuthorizationCatalogEntry Entry(string resourceKind, string action) =>
        ControlPlaneAuthorizationCatalog.Entries.Single(entry =>
            entry.ResourceKind == resourceKind && entry.Action == action);

    private static CerbosAttributeSet Attributes(
        IReadOnlyDictionary<string, string>? strings = null,
        IReadOnlyDictionary<string, bool>? booleans = null,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? stringLists = null) =>
        new(
            strings ?? new Dictionary<string, string>(),
            booleans ?? new Dictionary<string, bool>(),
            stringLists ?? new Dictionary<string, IReadOnlyList<string>>());

    private sealed class PartnerActor(Guid partnerAccountId) : ICurrentActor
    {
        public bool IsAuthenticated => true;
        public CurrentActorKind Kind => CurrentActorKind.PartnerMachine;
        public string Subject => "test-partner-machine";
        public Guid? PartnerAccountId => partnerAccountId;
        public IReadOnlySet<string> Roles { get; } = new HashSet<string>();
        public IReadOnlySet<string> Scopes { get; } = PartnerScopes.ToHashSet(StringComparer.Ordinal);
        public Guid? SupportGrantId => null;
    }
}
