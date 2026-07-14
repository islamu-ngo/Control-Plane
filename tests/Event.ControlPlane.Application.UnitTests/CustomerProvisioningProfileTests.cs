// ABOUTME: Verifies closed customer profile policy, deterministic hashing, ownership, and revision governance.
// ABOUTME: Covers invalid axes, ceilings, raw-secret denial, immutable cloning, and exact-hash approval.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Customers;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Onboarding;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class CustomerProvisioningProfileTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 7, 12, 11, 30, 0, TimeSpan.Zero);
    private static readonly Guid PartnerId =
        Guid.Parse("01980f0c-4300-7000-8000-000000000001");
    private static readonly Guid CustomerId =
        Guid.Parse("01980f0c-4300-7000-8000-000000000002");
    private static readonly Guid PlanVersionId =
        Guid.Parse("01980f0c-4300-7000-8000-000000000003");

    [Test]
    public async Task ClosedPolicy_RejectsInvalidAxesCeilingsAndRawSecrets()
    {
        await Assert.That(() => CustomerProvisioningProfile.ForDedicatedInstance(
                InfrastructurePlacement.DedicatedServer,
                EventReleaseChannel.Stable,
                "1.2.3",
                EventResourceProfile.Standard,
                EventKeycloakMode.External,
                EventAuthorizationMode.Local,
                CustomerProvisioningStorageMode.LocalPersistent,
                EventEmailMode.Disabled,
                EventBackupProfile.Standard7Days,
                SecretReferences(),
                EventDomainSettings.Create(
                    new Uri("https://events.example.test"),
                    "*.events.example.test",
                    null),
                []))
            .Throws<ArgumentException>();
        await Assert.That(() => EventTenantQuotaPolicy.Create("events.maximum", 11, 10))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => CustomerProvisioningProfile.ForTenantInExistingInstance(
                0,
                TenantDefaults([], []),
                []))
            .Throws<ArgumentException>();
        await Assert.That(() => CustomerProvisioningProfile.ForTenantInExistingInstance(
                100_001,
                TenantDefaults([], []),
                []))
            .Throws<ArgumentException>();
        await Assert.That(() => CustomerProvisioningSecretReferences.Create(
                "raw-password",
                "secret://setup/token",
                "secret://keycloak/client",
                null,
                null,
                null,
                null,
                null,
                null))
            .Throws<ArgumentException>();
        await Assert.That(() => CustomerProvisioningProfile.ForDedicatedInstance(
                InfrastructurePlacement.DedicatedServer,
                EventReleaseChannel.Stable,
                "1.2.3",
                EventResourceProfile.Standard,
                EventKeycloakMode.External,
                EventAuthorizationMode.ExternalCerbos,
                CustomerProvisioningStorageMode.LocalPersistent,
                EventEmailMode.Disabled,
                EventBackupProfile.Standard7Days,
                SecretReferences(),
                EventDomainSettings.Create(
                    new Uri("https://events.example.test"),
                    "events.example.test",
                    null),
                []))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task CanonicalHash_IsOrderIndependentAndCopiesMutableInputs()
    {
        var modules = new List<EventModulePolicy>
        {
            EventModulePolicy.Create("events.submissions"),
            EventModulePolicy.Create("events.core")
        };
        var quotas = new List<EventTenantQuotaPolicy>
        {
            EventTenantQuotaPolicy.Create("users.maximum", 50, 100),
            EventTenantQuotaPolicy.Create("events.maximum", 10, 20)
        };
        var settings = new List<Event.ControlPlane.Domain.Onboarding.EventTenantInitialSetting>
        {
            Event.ControlPlane.Domain.Onboarding.EventTenantInitialSetting.Create(
                "appearance.themeMode",
                EventTenantSettingValueKind.String,
                "system"),
            Event.ControlPlane.Domain.Onboarding.EventTenantInitialSetting.Create(
                "event.userSubmissionEnabled",
                EventTenantSettingValueKind.Boolean,
                "true")
        };
        var first = CustomerProvisioningProfile.ForTenantInExistingInstance(
            100,
            TenantDefaults(quotas, settings),
            modules);
        var second = CustomerProvisioningProfile.ForTenantInExistingInstance(
            100,
            TenantDefaults(quotas.AsEnumerable().Reverse(), settings.AsEnumerable().Reverse()),
            modules.AsEnumerable().Reverse());

        modules.Clear();
        quotas.Clear();
        settings.Clear();
        var firstCanonical = CustomerProvisioningProfileCanonicalizer.Canonicalize(first);
        var secondCanonical = CustomerProvisioningProfileCanonicalizer.Canonicalize(second);

        await Assert.That(first.AllowedModules.Count).IsEqualTo(2);
        await Assert.That(first.TenantDefaults!.QuotaPolicies.Count).IsEqualTo(2);
        await Assert.That(firstCanonical.Json).IsEqualTo(secondCanonical.Json);
        await Assert.That(firstCanonical.Hash).IsEqualTo(secondCanonical.Hash);
    }

    [Test]
    public async Task Revision_CloneIsImmutableAndApprovalRequiresExactHash()
    {
        var source = CustomerProvisioningProfileRevision.CreateDraft(
            Guid.Parse("01980f0c-4300-7000-8000-000000000010"),
            PartnerId,
            CustomerId,
            1,
            TenantProfile(),
            "operator-123",
            Now);
        var clone = source.CloneDraft(
            Guid.Parse("01980f0c-4300-7000-8000-000000000011"),
            2,
            null,
            "operator-456",
            Now.AddMinutes(1));

        await Assert.That(clone.BasedOnRevisionId).IsEqualTo(source.Id);
        await Assert.That(clone.ProfileHash).IsEqualTo(source.ProfileHash);
        await Assert.That(ReferenceEquals(clone.Profile, source.Profile)).IsFalse();
        await Assert.That(ReferenceEquals(
                clone.Profile.TenantDefaults,
                source.Profile.TenantDefaults))
            .IsFalse();
        await Assert.That(ReferenceEquals(
                clone.Profile.TenantDefaults!.QuotaPolicies.Single(),
                source.Profile.TenantDefaults!.QuotaPolicies.Single()))
            .IsFalse();
        await Assert.That(ReferenceEquals(
                clone.Profile.TenantDefaults.InitialSettings.Single(),
                source.Profile.TenantDefaults.InitialSettings.Single()))
            .IsFalse();
        await Assert.That(() => clone.Approve(
                new string('f', 64),
                "approver-123",
                Now.AddMinutes(2)))
            .Throws<InvalidOperationException>();
        clone.Approve(clone.ProfileHash, "approver-123", Now.AddMinutes(2));

        await Assert.That(source.Status).IsEqualTo(CustomerProvisioningProfileRevisionStatus.Draft);
        await Assert.That(clone.Status).IsEqualTo(CustomerProvisioningProfileRevisionStatus.Approved);
        await Assert.That(clone.ApprovedByActorId).IsEqualTo("approver-123");
    }

    [Test]
    public async Task HumanWorkflow_IsCustomerScopedAuditedAndHashBound()
    {
        var partner = PartnerAccount.Create(PartnerId, "Partner", Now);
        var ownedCustomer = CustomerAccount.Create(CustomerId, PartnerId, "Customer", null, null, Now);
        var profiles = new InMemoryProfileRepository();
        var audits = new RecordingAuditWriter();
        var handler = Handler(
            partner,
            ownedCustomer,
            profiles,
            audits,
            Guid.Parse("01980f0c-4300-7000-8000-000000000020"),
            Guid.Parse("01980f0c-4300-7000-8000-000000000021"),
            Guid.Parse("01980f0c-4300-7000-8000-000000000022"),
            Guid.Parse("01980f0c-4300-7000-8000-000000000023"),
            Guid.Parse("01980f0c-4300-7000-8000-000000000024"));

        var created = await handler.Handle(
            new CreateCustomerProvisioningProfileCommand(CustomerId, TenantProfileInput()),
            CancellationToken.None);
        var cloned = await handler.Handle(
            new CloneCustomerProvisioningProfileCommand(
                CustomerId,
                1,
                created.Value!.ProfileHash,
                null),
            CancellationToken.None);
        var approved = await handler.Handle(
            new ApproveCustomerProvisioningProfileCommand(
                CustomerId,
                2,
                cloned.Value!.ProfileHash),
            CancellationToken.None);

        await Assert.That(created.IsSuccess).IsTrue();
        await Assert.That(cloned.Value!.BasedOnRevisionId).IsEqualTo(created.Value!.Id);
        await Assert.That(approved.Value!.Status)
            .IsEqualTo(CustomerProvisioningProfileRevisionStatus.Approved);
        await Assert.That(audits.Entries.Count).IsEqualTo(3);

        var foreignCustomer = CustomerAccount.Create(
            Guid.Parse("01980f0c-4300-7000-8000-000000000030"),
            Guid.Parse("01980f0c-4300-7000-8000-000000000031"),
            "Foreign",
            null,
            null,
            Now);
        var foreignHandler = Handler(
            partner,
            foreignCustomer,
            profiles,
            new RecordingAuditWriter(),
            Guid.Parse("01980f0c-4300-7000-8000-000000000032"));
        var denied = await foreignHandler.Handle(
            new GetCustomerProvisioningProfileQuery(foreignCustomer.Id, 1),
            CancellationToken.None);

        await Assert.That(denied.IsSuccess).IsFalse();
        await Assert.That(denied.Error!.Code).IsEqualTo("customer_not_found");
    }

    [Test]
    public async Task TenantProfile_RejectsSingleTenantBeforePersistence()
    {
        var profiles = new InMemoryProfileRepository();
        var audits = new RecordingAuditWriter();
        var handler = Handler(
            PartnerAccount.Create(PartnerId, "Partner", Now),
            CustomerAccount.Create(CustomerId, PartnerId, "Customer", null, null, Now),
            profiles,
            audits);

        var result = await handler.Handle(
            new CreateCustomerProvisioningProfileCommand(
                CustomerId,
                TenantProfileInput() with { EventDeploymentMode = EventDeploymentMode.SingleTenant }),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("customer_profile_invalid");
        await Assert.That((await profiles.ListAsync(PartnerId, CustomerId, CancellationToken.None)).Count)
            .IsEqualTo(0);
        await Assert.That(audits.Entries).IsEmpty();
    }

    [Test]
    public async Task ProfileInput_RejectsNullNestedValuesBeforePersistence()
    {
        var profiles = new InMemoryProfileRepository();
        var audits = new RecordingAuditWriter();
        var handler = Handler(
            PartnerAccount.Create(PartnerId, "Partner", Now),
            CustomerAccount.Create(CustomerId, PartnerId, "Customer", null, null, Now),
            profiles,
            audits);
        var baseline = TenantProfileInput();
        var invalid = new[]
        {
            baseline with { AllowedModuleKeys = [null] },
            baseline with
            {
                TenantDefaults = baseline.TenantDefaults! with { QuotaPolicies = [null] }
            },
            baseline with
            {
                TenantDefaults = baseline.TenantDefaults! with { InitialSettings = [null] }
            },
            DedicatedProfileInput() with
            {
                Domains = new CustomerProvisioningDomainsInput(
                    null!,
                    "customer.example.test",
                    null)
            }
        };

        foreach (var input in invalid)
        {
            var result = await handler.Handle(
                new CreateCustomerProvisioningProfileCommand(CustomerId, input),
                CancellationToken.None);
            await Assert.That(result.Error!.Code).IsEqualTo("customer_profile_invalid");
        }

        await Assert.That((await profiles.ListAsync(PartnerId, CustomerId, CancellationToken.None)).Count)
            .IsEqualTo(0);
        await Assert.That(audits.Entries).IsEmpty();
    }

    [Test]
    public async Task ConcurrentRevisionInsert_ReturnsStableConflictWithoutAudit()
    {
        var profiles = new InMemoryProfileRepository();
        var audits = new RecordingAuditWriter();
        var handler = Handler(
            PartnerAccount.Create(PartnerId, "Partner", Now),
            CustomerAccount.Create(CustomerId, PartnerId, "Customer", null, null, Now),
            profiles,
            audits,
            Guid.Parse("01980f0c-4300-7000-8000-000000000050"),
            Guid.Parse("01980f0c-4300-7000-8000-000000000051"),
            Guid.Parse("01980f0c-4300-7000-8000-000000000052"));
        var created = await handler.Handle(
            new CreateCustomerProvisioningProfileCommand(CustomerId, TenantProfileInput()),
            CancellationToken.None);
        profiles.RejectNextAdd = true;

        var conflict = await handler.Handle(
            new CloneCustomerProvisioningProfileCommand(
                CustomerId,
                1,
                created.Value!.ProfileHash,
                null),
            CancellationToken.None);

        await Assert.That(conflict.Error!.Code).IsEqualTo("customer_profile_revision_conflict");
        await Assert.That((await profiles.ListAsync(PartnerId, CustomerId, CancellationToken.None)).Count)
            .IsEqualTo(1);
        await Assert.That(audits.Entries.Count).IsEqualTo(1);
    }

    private static CustomerProvisioningProfileCommandHandler Handler(
        PartnerAccount partner,
        CustomerAccount customer,
        InMemoryProfileRepository profiles,
        RecordingAuditWriter audits,
        params Guid[] generatedIds)
    {
        var partners = new StubPartnerRepository(partner);
        var customers = new StubCustomerRepository(customer);
        return new(
            partners,
            customers,
            profiles,
            CapacityPolicyTestFixtures.Create(
                partners,
                customers,
                profiles: profiles),
            new ImmediateUnitOfWork(),
            new SequenceUuidGenerator(generatedIds),
            new FixedClock(Now),
            new HumanActor(),
            new FixedRequestContext(),
            audits);
    }

    private static CustomerProvisioningProfile TenantProfile() =>
        CustomerProvisioningProfile.ForTenantInExistingInstance(
            100,
            TenantDefaults(
                [EventTenantQuotaPolicy.Create("events.maximum", 10, 20)],
                [Event.ControlPlane.Domain.Onboarding.EventTenantInitialSetting.Create(
                    "appearance.language",
                    EventTenantSettingValueKind.String,
                    "en")]),
            [EventModulePolicy.Create("events.core")]);

    private static EventTenantProvisioningDefaults TenantDefaults(
        IEnumerable<EventTenantQuotaPolicy> quotas,
        IEnumerable<Event.ControlPlane.Domain.Onboarding.EventTenantInitialSetting> settings) =>
        EventTenantProvisioningDefaults.Create(
            "community",
            PlanVersionId,
            quotas,
            "customer",
            "customer.example.test",
            "Customer",
            new Uri("https://assets.example.test/logo.png"),
            new Uri("https://assets.example.test/favicon.png"),
            new Uri("https://assets.example.test/theme.css"),
            settings);

    private static CustomerProvisioningProfileInput TenantProfileInput() =>
        new(
            CustomerProvisioningProfile.CurrentSchemaVersion,
            ClientFulfillmentMode.TenantInExistingInstance,
            EventDeploymentMode.MultiTenant,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            ["events.core"],
            100,
            new CustomerTenantProvisioningDefaultsInput(
                "community",
                PlanVersionId,
                [new CustomerTenantQuotaPolicyInput("events.maximum", 10, 20)],
                "customer",
                "customer.example.test",
                "Customer",
                new Uri("https://assets.example.test/logo.png"),
                null,
                null,
                [new CustomerTenantInitialSettingInput(
                    "appearance.language",
                    EventTenantSettingValueKind.String,
                    "en")]),
            null);

    private static CustomerProvisioningProfileInput DedicatedProfileInput() =>
        new(
            CustomerProvisioningProfile.CurrentSchemaVersion,
            ClientFulfillmentMode.DedicatedInstance,
            EventDeploymentMode.SingleTenant,
            InfrastructurePlacement.DedicatedServer,
            EventReleaseChannel.Stable,
            "1.2.3",
            EventResourceProfile.Standard,
            EventKeycloakMode.External,
            EventAuthorizationMode.Local,
            CustomerProvisioningStorageMode.LocalPersistent,
            EventEmailMode.Disabled,
            EventBackupProfile.Standard7Days,
            new CustomerProvisioningDomainsInput(
                new Uri("https://customer.example.test"),
                "customer.example.test",
                null),
            [],
            null,
            null,
            new CustomerProvisioningSecretReferencesInput(
                "secret://database/primary",
                "secret://setup/token",
                "secret://keycloak/client",
                null,
                null,
                null,
                null,
                null,
                null));

    private static CustomerProvisioningSecretReferences SecretReferences() =>
        CustomerProvisioningSecretReferences.Create(
            "secret://database/primary",
            "secret://setup/token",
            "secret://keycloak/client",
            null,
            null,
            null,
            null,
            null,
            null);

    private sealed class StubPartnerRepository(PartnerAccount partner) : IPartnerAccountRepository
    {
        public Task AcquireCapacityLockAsync(
            Guid partnerAccountId,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }

        public Task<PartnerAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(partner.Id == id ? partner : null);

        public Task<PartnerAccount?> GetActiveAsync(CancellationToken cancellationToken) =>
            Task.FromResult<PartnerAccount?>(partner);

        public Task AddAsync(PartnerAccount partnerAccount, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class StubCustomerRepository(CustomerAccount customer) : ICustomerAccountRepository
    {
        public Task<int> CountActiveAsync(
            Guid partnerAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(customer.PartnerAccountId == partnerAccountId
                && customer.Status == AccountStatus.Active
                    ? 1
                    : 0);

        public Task<CustomerAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(customer.Id == id ? customer : null);

        public Task<PaginatedResult<CustomerAccount>> ListAsync(
            IQuerySpecification<CustomerAccount> specification,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(CustomerAccount customerAccount, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class InMemoryProfileRepository : ICustomerProvisioningProfileRevisionRepository
    {
        private readonly List<CustomerProvisioningProfileRevision> _values = [];

        public bool RejectNextAdd { get; set; }

        public Task<int> CountByCustomerAsync(
            Guid partnerAccountId,
            Guid customerAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(_values.Count(value =>
                value.PartnerAccountId == partnerAccountId
                && value.CustomerAccountId == customerAccountId));

        public Task<CustomerProvisioningProfileRevision?> GetAsync(
            Guid partnerAccountId,
            Guid customerAccountId,
            long revision,
            CancellationToken cancellationToken) =>
            Task.FromResult(_values.SingleOrDefault(value =>
                value.PartnerAccountId == partnerAccountId
                && value.CustomerAccountId == customerAccountId
                && value.Revision == revision));

        public Task<CustomerProvisioningProfileRevision?> GetLatestAsync(
            Guid partnerAccountId,
            Guid customerAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(_values
                .Where(value => value.PartnerAccountId == partnerAccountId
                    && value.CustomerAccountId == customerAccountId)
                .OrderByDescending(value => value.Revision)
                .FirstOrDefault());

        public Task<IReadOnlyList<CustomerProvisioningProfileRevision>> ListAsync(
            Guid partnerAccountId,
            Guid customerAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<CustomerProvisioningProfileRevision>>(_values
                .Where(value => value.PartnerAccountId == partnerAccountId
                    && value.CustomerAccountId == customerAccountId)
                .OrderByDescending(value => value.Revision)
                .ToArray());

        public Task<bool> TryAddAsync(
            CustomerProvisioningProfileRevision revision,
            CancellationToken cancellationToken)
        {
            if (RejectNextAdd)
            {
                RejectNextAdd = false;
                return Task.FromResult(false);
            }

            _values.Add(revision);
            return Task.FromResult(true);
        }
    }

    private sealed class ImmediateUnitOfWork : IUnitOfWork
    {
        public Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken) =>
            operation(cancellationToken);

        public Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken) =>
            operation(cancellationToken);
    }

    private sealed class SequenceUuidGenerator(params Guid[] values) : IUuidGenerator
    {
        private readonly Queue<Guid> _values = new(values);

        public Guid New() => _values.Dequeue();
    }

    private sealed class FixedClock(DateTimeOffset value) : IClock
    {
        public DateTimeOffset UtcNow => value;
    }

    private sealed class HumanActor : ICurrentActor
    {
        public bool IsAuthenticated => true;
        public CurrentActorKind Kind => CurrentActorKind.HumanOperator;
        public string? Subject => "operator-123";
        public Guid? PartnerAccountId => PartnerId;
        public IReadOnlySet<string> Roles { get; } = new HashSet<string> { "control-plane-operator" };
        public IReadOnlySet<string> Scopes { get; } = new HashSet<string> { "control-plane.operator" };
        public Guid? SupportGrantId => null;
    }

    private sealed class FixedRequestContext : IRequestContext
    {
        public string CorrelationId => "01980f0c-4300-7000-8000-000000000040";
    }

    private sealed class RecordingAuditWriter : IAuditWriter
    {
        public List<AuditEntry> Entries { get; } = [];

        public Task AppendAsync(AuditEntry auditEntry, CancellationToken cancellationToken)
        {
            Entries.Add(auditEntry);
            return Task.CompletedTask;
        }
    }
}
