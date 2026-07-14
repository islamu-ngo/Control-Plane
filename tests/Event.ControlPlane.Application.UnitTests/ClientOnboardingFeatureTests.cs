// ABOUTME: Verifies partner isolation, deterministic replay, target axes, and bounded onboarding evidence.
// ABOUTME: Uses in-memory spies to prove Event preflight is read-only and tenant execution never needs Coolify.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Customers;
using Event.ControlPlane.Application.Features.Onboarding;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Messaging;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Operations;
using Event.ControlPlane.Domain.Observability;
using Event.ControlPlane.Domain.Registration;
using FluentValidation;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class ClientOnboardingFeatureTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 7, 12, 14, 0, 0, TimeSpan.Zero);
    private static readonly Guid PartnerId = Id(1);
    private static readonly Guid OtherPartnerId = Id(2);
    private static readonly Guid CustomerId = Id(3);
    private static readonly Guid ProfileId = Id(4);
    private static readonly Guid PlanVersionId = Id(5);
    private static readonly Guid TargetOneId = Id(6);
    private static readonly Guid TargetTwoId = Id(7);
    private static readonly Guid OtherCustomerId = Id(8);
    private static readonly Guid ForeignCustomerTargetId = Id(9);

    [Test]
    public async Task DuplicateExternalReference_ReplaysSameHashAndRejectsDifferentHash()
    {
        var fixture = Fixture();
        var request = await fixture.CreateRequestAsync(TargetOneId, "preview-create-1");

        var first = await fixture.Handler.Handle(
            new CreateClientOnboardingCommand(request, "create-1"),
            CancellationToken.None);
        var replay = await fixture.Handler.Handle(
            new CreateClientOnboardingCommand(request, "create-2"),
            CancellationToken.None);
        var secondTargetRequest = await fixture.CreateRequestAsync(TargetTwoId, "preview-create-2");
        var conflict = await fixture.Handler.Handle(
            new CreateClientOnboardingCommand(
                secondTargetRequest,
                "create-3"),
            CancellationToken.None);

        await Assert.That(first.IsSuccess).IsTrue();
        await Assert.That(replay.IsSuccess).IsTrue();
        await Assert.That(replay.Value!.Id).IsEqualTo(first.Value!.Id);
        await Assert.That(conflict.IsSuccess).IsFalse();
        await Assert.That(conflict.Error!.Code)
            .IsEqualTo("onboarding_external_reference_conflict");
        await Assert.That(fixture.Orders.Orders).HasSingleItem();
        await Assert.That(fixture.Audits.Entries.Count).IsEqualTo(3);
    }

    [Test]
    public async Task ForeignPartnerOrder_IsHiddenAsNotFound()
    {
        var fixture = Fixture();
        var foreignOrder = ClientOnboardingOrder.Create(
            Id(80),
            OtherPartnerId,
            CustomerId,
            "erp",
            "foreign-order",
            ClientFulfillmentSelection.ForTenantInExistingInstance(
                TargetOneId,
                EventDeploymentMode.MultiTenant),
            ProfileId,
            Binding(81),
            null,
            new string('a', 64),
            "foreign-machine",
            Now);
        fixture.Orders.Orders.Add(foreignOrder);

        var result = await fixture.Handler.Handle(
            new GetClientOnboardingOrderQuery(foreignOrder.Id),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code)
            .IsEqualTo("client_onboarding_order_not_found");
    }

    [Test]
    public async Task TenantRequest_WithSingleTenantAxis_IsRejectedBeforePersistence()
    {
        var fixture = Fixture();
        var invalid = fixture.Request(TargetOneId) with
        {
            EventDeploymentMode = EventDeploymentMode.SingleTenant
        };

        await Assert.That(async () => await fixture.Handler.Handle(
                new PreviewClientOnboardingCommand(invalid, "preview-1"),
                CancellationToken.None))
            .Throws<ValidationException>();
        await Assert.That(fixture.Orders.Orders).IsEmpty();
        await Assert.That(fixture.Audits.Entries).IsEmpty();
        await Assert.That(fixture.EventClient.PreflightCalls).IsEqualTo(0);
    }

    [Test]
    public async Task TenantRequest_WithNullAdministrator_IsRejectedByApplicationValidation()
    {
        var fixture = Fixture();
        var invalid = fixture.Request(TargetOneId) with
        {
            Tenant = fixture.Request(TargetOneId).Tenant! with
            {
                Administrator = null
            }
        };

        await Assert.That(async () => await fixture.Handler.Handle(
                new PreviewClientOnboardingCommand(invalid, "preview-null-administrator"),
                CancellationToken.None))
            .Throws<ValidationException>();
        await Assert.That(fixture.Orders.Orders).IsEmpty();
        await Assert.That(fixture.EventClient.PreflightCalls).IsEqualTo(0);
    }

    [Test]
    public async Task TargetOwnedByDifferentCustomer_IsHiddenBeforePersistence()
    {
        var fixture = Fixture();

        var result = await fixture.Handler.Handle(
            new PreviewClientOnboardingCommand(
                fixture.Request(ForeignCustomerTargetId),
                "preview-foreign-customer"),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("managed_event_instance_not_found");
        await Assert.That(fixture.Orders.Orders).IsEmpty();
        await Assert.That(fixture.Audits.Entries).IsEmpty();
    }

    [Test]
    public async Task Preview_ReplaysSameKeyAndConflictsOnDifferentRequestWithOneAudit()
    {
        var fixture = Fixture();

        var first = await fixture.Handler.Handle(
            new PreviewClientOnboardingCommand(fixture.Request(TargetOneId), "preview-1"),
            CancellationToken.None);
        var replay = await fixture.Handler.Handle(
            new PreviewClientOnboardingCommand(fixture.Request(TargetOneId), "preview-1"),
            CancellationToken.None);
        var conflict = await fixture.Handler.Handle(
            new PreviewClientOnboardingCommand(fixture.Request(TargetTwoId), "preview-1"),
            CancellationToken.None);

        await Assert.That(first.IsSuccess).IsTrue();
        await Assert.That(replay.Value!.RequestHash).IsEqualTo(first.Value!.RequestHash);
        await Assert.That(conflict.IsSuccess).IsFalse();
        await Assert.That(conflict.Error!.Code).IsEqualTo("idempotency_key_conflict");
        await Assert.That(fixture.Audits.Entries).HasSingleItem();
        await Assert.That(fixture.Audits.Entries[0].Action)
            .IsEqualTo("client-onboarding.previewed");
    }

    [Test]
    public async Task ScheduledOperation_IsReadableThroughOwnedOnboardingQuery()
    {
        var fixture = Fixture();
        var request = await fixture.CreateRequestAsync(TargetOneId, "preview-operation");
        var created = await fixture.Handler.Handle(
            new CreateClientOnboardingCommand(request, "create-operation"),
            CancellationToken.None);
        await fixture.Handler.Handle(
            new ApproveClientOnboardingCommand(created.Value!.Id, "approve-operation"),
            CancellationToken.None);
        var executed = await fixture.Handler.Handle(
            new ExecuteClientOnboardingCommand(created.Value.Id, "execute-operation"),
            CancellationToken.None);

        var operation = await fixture.Handler.Handle(
            new GetClientOnboardingOperationQuery(created.Value.Id),
            CancellationToken.None);

        await Assert.That(operation.IsSuccess).IsTrue();
        await Assert.That(operation.Value!.Id)
            .IsEqualTo(executed.Value!.CurrentOperationId!.Value);
        await Assert.That(operation.Value.OnboardingOrderId).IsEqualTo(created.Value.Id);
        await Assert.That(operation.Value.Status).IsEqualTo(ProvisioningOperationStatus.Pending);
    }

    [Test]
    public async Task PartnerCustomerExternalReference_ReplaysOrConflictsAcrossKeys()
    {
        var partner = PartnerAccount.Create(PartnerId, "Partner", Now.AddMinutes(-10));
        var customers = new CustomerRepository();
        var audits = new AuditWriter();
        var clock = new FixedClock(Now);
        var partners = new PartnerRepository(partner);
        var handler = new CreatePartnerCustomerAccountCommandHandler(
            partners,
            customers,
            CapacityPolicyTestFixtures.Create(partners, customers),
            new IdempotencyService(
                new IdempotencyRepository(),
                clock,
                new UuidGenerator()),
            new ImmediateUnitOfWork(),
            audits,
            new MachineActor(PartnerId),
            new FixedRequestContext(),
            new UuidGenerator(),
            clock);

        var first = await handler.Handle(
            new CreatePartnerCustomerAccountCommand(
                "Customer",
                "external-001",
                "attribution-001",
                "customer-1"),
            CancellationToken.None);
        var replay = await handler.Handle(
            new CreatePartnerCustomerAccountCommand(
                "Customer",
                "external-001",
                "attribution-001",
                "customer-2"),
            CancellationToken.None);
        var conflict = await handler.Handle(
            new CreatePartnerCustomerAccountCommand(
                "Different Customer",
                "external-001",
                "attribution-001",
                "customer-3"),
            CancellationToken.None);

        await Assert.That(first.IsSuccess).IsTrue();
        await Assert.That(replay.Value!.Id).IsEqualTo(first.Value!.Id);
        await Assert.That(conflict.IsSuccess).IsFalse();
        await Assert.That(conflict.Error!.Code)
            .IsEqualTo("customer_external_reference_conflict");
        await Assert.That(customers.Customers).HasSingleItem();
        await Assert.That(audits.Entries).HasSingleItem();
    }

    [Test]
    public async Task Timeline_IsBoundedAndCapturesImmutableStateSnapshots()
    {
        var order = ClientOnboardingOrder.Create(
            Id(90),
            PartnerId,
            CustomerId,
            "erp",
            "timeline-order",
            ClientFulfillmentSelection.ForTenantInExistingInstance(
                TargetOneId,
                EventDeploymentMode.MultiTenant),
            ProfileId,
            Binding(91),
            null,
            new string('b', 64),
            "machine",
            Now);
        for (var index = 0; index < ClientOnboardingOrder.MaximumEvents; index++)
        {
            order.AppendEvent(
                Guid.CreateVersion7(),
                ClientOnboardingOrderEventKind.Created,
                "machine",
                "correlation",
                null,
                null,
                Now);
        }

        await Assert.That(order.Events.Count)
            .IsEqualTo(ClientOnboardingOrder.MaximumEvents);
        order.Fail(Now.AddMinutes(1));
        order.AppendEvent(
            Guid.CreateVersion7(),
            ClientOnboardingOrderEventKind.Failed,
            "provisioning-operation-runner",
            "correlation",
            null,
            "terminal_failure",
            Now.AddMinutes(1));
        await Assert.That(order.Events.Count)
            .IsEqualTo(ClientOnboardingOrder.MaximumEvents);
        await Assert.That(order.Events[^1].Kind)
            .IsEqualTo(ClientOnboardingOrderEventKind.Failed);
        await Assert.That(order.Events[0].State).IsEqualTo(ClientOnboardingOrderState.Draft);
    }

    [Test]
    public async Task OnboardingHttpHandler_UsesEventPreflightButHasNoCoolifyDependency()
    {
        var dependencyTypes = typeof(ClientOnboardingHandler)
            .GetConstructors()
            .Single()
            .GetParameters()
            .Select(parameter => parameter.ParameterType)
            .ToArray();

        await Assert.That(dependencyTypes.Contains(typeof(ICoolifyClient))).IsFalse();
        await Assert.That(dependencyTypes.Contains(typeof(IEventManagementClient))).IsTrue();
    }

    [Test]
    public async Task OrderView_AffordancesRequireExactPartnerMachineScopes()
    {
        var readOnly = Fixture(new HashSet<string>(StringComparer.Ordinal)
        {
            PartnerMachineScopes.OnboardingRead
        });
        var request = await readOnly.CreateRequestAsync(TargetOneId, "preview-read-only");

        var created = await readOnly.Handler.Handle(
            new CreateClientOnboardingCommand(request, "create-read-only"),
            CancellationToken.None);

        await Assert.That(created.Value!.CanRead).IsTrue();
        await Assert.That(created.Value.CanApprove).IsFalse();
        await Assert.That(created.Value.CanCancel).IsFalse();

        var fullyScoped = Fixture();
        var fullRequest = await fullyScoped.CreateRequestAsync(TargetOneId, "preview-full-scope");
        var fullCreated = await fullyScoped.Handler.Handle(
            new CreateClientOnboardingCommand(fullRequest, "create-full-scope"),
            CancellationToken.None);

        await Assert.That(fullCreated.Value!.CanRead).IsTrue();
        await Assert.That(fullCreated.Value.CanApprove).IsTrue();
        await Assert.That(fullCreated.Value.CanCancel).IsTrue();
    }

    [Test]
    public async Task UnknownTenantScheduleEffect_RejectsCancelAndRetryWithoutNewOperation()
    {
        var fixture = Fixture();
        var request = await fixture.CreateRequestAsync(TargetOneId, "preview-ambiguous");
        var created = await fixture.Handler.Handle(
            new CreateClientOnboardingCommand(request, "create-ambiguous"),
            CancellationToken.None);
        await fixture.Handler.Handle(
            new ApproveClientOnboardingCommand(created.Value!.Id, "approve-ambiguous"),
            CancellationToken.None);
        var executed = await fixture.Handler.Handle(
            new ExecuteClientOnboardingCommand(created.Value.Id, "execute-ambiguous"),
            CancellationToken.None);
        var operation = fixture.Operations.Items.Single();
        operation.AcquireLease("worker-1", Now, TimeSpan.FromTicks(1));
        var revalidationAttempt = operation.StartAttempt(
            Id(90),
            ProvisioningOperationSteps.RevalidateTenantPreflight,
            "worker-1",
            Now);
        operation.CompleteAttempt(
            revalidationAttempt.Id,
            "worker-1",
            true,
            null,
            null,
            null,
            Now);
        operation.AdvanceStep(
            "worker-1",
            ProvisioningOperationSteps.RevalidateTenantPreflight,
            ProvisioningOperationSteps.ScheduleTenantProvisioning,
            Now);
        operation.ReleaseLease("worker-1", Now);
        operation.AcquireLease("worker-1", Now, TimeSpan.FromTicks(1));
        operation.StartAttempt(
            Id(91),
            ProvisioningOperationSteps.ScheduleTenantProvisioning,
            "worker-1",
            Now);

        var cancel = await fixture.Handler.Handle(
            new CancelClientOnboardingCommand(created.Value.Id, "cancel-ambiguous"),
            CancellationToken.None);

        await Assert.That(cancel.IsSuccess).IsFalse();
        await Assert.That(cancel.Error!.Code).IsEqualTo("onboarding_manual_reconciliation_required");
        await Assert.That(operation.CancellationRequestedAt).IsNull();
        await Assert.That(fixture.Orders.Orders.Single().State)
            .IsEqualTo(ClientOnboardingOrderState.Executing);

        var reconciledAt = Now.AddTicks(1);
        operation.AcquireLease("worker-2", reconciledAt, TimeSpan.FromTicks(1));
        operation.MarkDrifted(
            "worker-2",
            ClientOnboardingExecutionSafety.TenantScheduleEffectAmbiguousCode,
            reconciledAt);
        fixture.Orders.Orders.Single().Fail(reconciledAt);
        var retry = await fixture.Handler.Handle(
            new RetryClientOnboardingCommand(created.Value.Id, "retry-ambiguous"),
            CancellationToken.None);

        await Assert.That(retry.IsSuccess).IsFalse();
        await Assert.That(retry.Error!.Code).IsEqualTo("onboarding_manual_reconciliation_required");
        await Assert.That(fixture.Operations.Items.Count).IsEqualTo(1);
        await Assert.That(executed.Value!.CurrentOperationId).IsEqualTo(operation.Id);
    }

    private static TestFixture Fixture(IReadOnlySet<string>? scopes = null)
    {
        var partner = PartnerAccount.Create(PartnerId, "Partner", Now.AddMinutes(-10));
        var customer = CustomerAccount.Create(
            CustomerId,
            PartnerId,
            "Customer",
            "customer-1",
            null,
            Now.AddMinutes(-10));
        var profile = CustomerProvisioningProfileRevision.CreateDraft(
            ProfileId,
            PartnerId,
            CustomerId,
            1,
            TenantProfile(),
            "operator",
            Now.AddMinutes(-9));
        profile.Approve(profile.ProfileHash, "operator", Now.AddMinutes(-8));
        var customers = new CustomerRepository(customer);
        var profiles = new ProfileRepository(profile);
        var instances = new ManagedInstanceRepository(
            CompatibleInstance(TargetOneId, CustomerId),
            CompatibleInstance(TargetTwoId, CustomerId),
            CompatibleInstance(ForeignCustomerTargetId, OtherCustomerId));
        var orders = new OnboardingOrderRepository();
        var callbackSubscriptions = new CallbackSubscriptionRepository();
        var callbackDeliveries = new CallbackDeliveryRepository();
        var outbox = new OutboxRepository();
        var operations = new ProvisioningOperationRepository(orders);
        var previews = new TenantPreviewRepository();
        var eventClient = new EventManagementClientSpy();
        var audits = new AuditWriter();
        var clock = new FixedClock(Now);
        var idempotency = new IdempotencyService(
            new IdempotencyRepository(),
            clock,
            new UuidGenerator());
        var partners = new PartnerRepository(partner);
        var capacity = CapacityPolicyTestFixtures.Create(
            partners,
            customers,
            instances,
            operations,
            orders,
            profiles);
        var handler = new ClientOnboardingHandler(
            partners,
            customers,
            profiles,
            instances,
            orders,
            callbackSubscriptions,
            callbackDeliveries,
            operations,
            capacity,
            idempotency,
            new ImmediateUnitOfWork(),
            audits,
            new MachineActor(
                PartnerId,
                scopes ?? new HashSet<string>(StringComparer.Ordinal)
                {
                    PartnerMachineScopes.OnboardingCreate,
                    PartnerMachineScopes.OnboardingRead,
                    PartnerMachineScopes.OnboardingCancel
                }),
            new FixedRequestContext(),
            new UuidGenerator(),
            clock,
            new ClientOnboardingRequestCanonicalizer(),
            new ClientOnboardingCallbackEnqueuer(
                callbackSubscriptions,
                callbackDeliveries,
                outbox,
                new UuidGenerator()),
            previews,
            new MachineCredentialRepository(),
            new SnapshotRepository(),
            eventClient,
            new ClientOnboardingTenantProvisioning());
        return new(handler, orders, operations, audits, profile, eventClient);
    }

    private static ManagedEventInstance CompatibleInstance(Guid id, Guid customerId)
    {
        var instance = ManagedEventInstance.CreateAdopted(
            id,
            customerId,
            "Shared Event",
            EventDeploymentMode.MultiTenant,
            ManagedEventEnvironment.Production,
            new Uri($"https://{id:N}.example.test"),
            Now.AddMinutes(-7));
        instance.Register(
            new Uri($"https://{id:N}.example.test/api/management"),
            Guid.CreateVersion7(),
            "1.0.0",
            "1.0",
            Guid.CreateVersion7(),
            new string('c', 64),
            Now.AddMinutes(-6));
        instance.RecordCompatibility(
            "1.0.0",
            InstanceCompatibilityState.Compatible,
            Now.AddMinutes(-5));
        return instance;
    }

    private static CustomerProvisioningProfile TenantProfile() =>
        CustomerProvisioningProfile.ForTenantInExistingInstance(
            100,
            EventTenantProvisioningDefaults.Create(
                "community",
                PlanVersionId,
                [EventTenantQuotaPolicy.Create("events.maximum", 10, 20)],
                "customer",
                "customer.example.test",
                "Customer",
                null,
                null,
                null,
                [Event.ControlPlane.Domain.Onboarding.EventTenantInitialSetting.Create(
                    "appearance.language",
                    EventTenantSettingValueKind.String,
                    "en")]),
            [EventModulePolicy.Create("events.core")]);

    private static Guid Id(int suffix) =>
        Guid.Parse($"01981111-0000-7000-8000-{suffix:D12}");

    private static ClientOnboardingExecutionBinding Binding(int suffix) =>
        new(Id(suffix), new string('a', 64), new string('b', 64), new string('c', 64));

    private sealed record TestFixture(
        ClientOnboardingHandler Handler,
        OnboardingOrderRepository Orders,
        ProvisioningOperationRepository Operations,
        AuditWriter Audits,
        CustomerProvisioningProfileRevision Profile,
        EventManagementClientSpy EventClient)
    {
        public ClientOnboardingRequestInput Request(Guid targetId) =>
            new(
                CustomerId,
                "ERP",
                "order-001",
                Profile.Revision,
                Profile.ProfileHash,
                ClientFulfillmentMode.TenantInExistingInstance,
                EventDeploymentMode.MultiTenant,
                null,
                targetId,
                Tenant: new ClientTenantProvisioningInput(
                    "Customer Community",
                    "customer-community",
                    new EventTenantAdministrator(
                        null,
                        new EventTenantAdministratorInvitation(
                            "admin@example.test",
                            "Admin",
                            "User",
                            "Customer Admin"))));

        public async Task<ClientOnboardingRequestInput> CreateRequestAsync(
            Guid targetId,
            string idempotencyKey)
        {
            var request = Request(targetId);
            var preview = await Handler.Handle(
                new PreviewClientOnboardingCommand(request, idempotencyKey),
                CancellationToken.None);
            return request with
            {
                PreviewId = preview.Value!.PreviewId,
                ExpectedPreviewHash = preview.Value.PreviewHash
            };
        }
    }

    private sealed class PartnerRepository(PartnerAccount partner) : IPartnerAccountRepository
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

    private sealed class CustomerRepository : ICustomerAccountRepository
    {
        public CustomerRepository(params CustomerAccount[] customers) =>
            Customers.AddRange(customers);

        public List<CustomerAccount> Customers { get; } = [];

        public Task<int> CountActiveAsync(
            Guid partnerAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Customers.Count(customer =>
                customer.PartnerAccountId == partnerAccountId
                && customer.Status == AccountStatus.Active));

        public Task<CustomerAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Customers.SingleOrDefault(customer => customer.Id == id));

        public Task<CustomerAccount?> GetByExternalReferenceAsync(
            Guid partnerAccountId,
            string externalReference,
            CancellationToken cancellationToken) =>
            Task.FromResult(Customers.SingleOrDefault(customer =>
                customer.PartnerAccountId == partnerAccountId
                && customer.ExternalReference == externalReference));

        public Task<PaginatedResult<CustomerAccount>> ListAsync(
            IQuerySpecification<CustomerAccount> specification,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(CustomerAccount customerAccount, CancellationToken cancellationToken)
        {
            Customers.Add(customerAccount);
            return Task.CompletedTask;
        }

        public Task<bool> TryAddAsync(
            CustomerAccount customerAccount,
            CancellationToken cancellationToken)
        {
            if (customerAccount.ExternalReference is not null
                && Customers.Any(existing =>
                    existing.PartnerAccountId == customerAccount.PartnerAccountId
                    && existing.ExternalReference == customerAccount.ExternalReference))
            {
                return Task.FromResult(false);
            }

            Customers.Add(customerAccount);
            return Task.FromResult(true);
        }
    }

    private sealed class ProfileRepository(params CustomerProvisioningProfileRevision[] revisions)
        : ICustomerProvisioningProfileRevisionRepository
    {
        public Task<int> CountByCustomerAsync(
            Guid partnerAccountId,
            Guid customerAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(revisions.Count(revision =>
                revision.PartnerAccountId == partnerAccountId
                && revision.CustomerAccountId == customerAccountId));

        public Task<CustomerProvisioningProfileRevision?> GetByIdAsync(
            Guid partnerAccountId,
            Guid customerAccountId,
            Guid id,
            CancellationToken cancellationToken) =>
            Task.FromResult(revisions.SingleOrDefault(revision =>
                revision.Id == id
                && revision.PartnerAccountId == partnerAccountId
                && revision.CustomerAccountId == customerAccountId));

        public Task<CustomerProvisioningProfileRevision?> GetAsync(
            Guid partnerAccountId,
            Guid customerAccountId,
            long revision,
            CancellationToken cancellationToken) =>
            Task.FromResult(revisions.SingleOrDefault(value =>
                value.PartnerAccountId == partnerAccountId
                && value.CustomerAccountId == customerAccountId
                && value.Revision == revision));

        public Task<CustomerProvisioningProfileRevision?> GetLatestAsync(
            Guid partnerAccountId,
            Guid customerAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(revisions
                .Where(value => value.PartnerAccountId == partnerAccountId
                    && value.CustomerAccountId == customerAccountId)
                .OrderByDescending(value => value.Revision)
                .FirstOrDefault());

        public Task<IReadOnlyList<CustomerProvisioningProfileRevision>> ListAsync(
            Guid partnerAccountId,
            Guid customerAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<CustomerProvisioningProfileRevision>>(
                revisions.Where(value => value.PartnerAccountId == partnerAccountId
                    && value.CustomerAccountId == customerAccountId).ToArray());

        public Task<bool> TryAddAsync(
            CustomerProvisioningProfileRevision revision,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class ManagedInstanceRepository(params ManagedEventInstance[] instances)
        : IManagedEventInstanceRepository
    {
        public Task<int> CountByCustomerAsync(
            Guid customerAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(instances.Count(instance =>
                instance.CustomerAccountId == customerAccountId));

        public Task<int> CountActiveByCustomerAsync(
            Guid customerAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(instances.Count(instance =>
                instance.CustomerAccountId == customerAccountId
                && instance.RegistrationState != InstanceRegistrationState.Revoked));

        public Task<ManagedEventInstance?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(instances.SingleOrDefault(instance => instance.Id == id));

        public Task<ManagedEventInstance?> GetByDeploymentIdAsync(
            Guid deploymentId,
            CancellationToken cancellationToken) =>
            Task.FromResult<ManagedEventInstance?>(null);

        public Task<ManagedEventInstance?> GetByPublicEndpointAsync(
            Uri publicEndpoint,
            CancellationToken cancellationToken) =>
            Task.FromResult<ManagedEventInstance?>(null);

        public Task<PaginatedResult<ManagedEventInstance>> ListAsync(
            IQuerySpecification<ManagedEventInstance> specification,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(ManagedEventInstance instance, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class OnboardingOrderRepository : IClientOnboardingOrderRepository
    {
        public List<ClientOnboardingOrder> Orders { get; } = [];

        public Task<int> CountActiveByCustomerAsync(
            Guid partnerAccountId,
            Guid customerAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Orders.Count(order =>
                order.PartnerAccountId == partnerAccountId
                && order.CustomerAccountId == customerAccountId
                && order.State is not ClientOnboardingOrderState.Completed
                    and not ClientOnboardingOrderState.Failed
                    and not ClientOnboardingOrderState.Cancelled));

        public Task<ClientOnboardingOrder?> GetAsync(
            Guid partnerAccountId,
            Guid orderId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Orders.SingleOrDefault(order =>
                order.PartnerAccountId == partnerAccountId && order.Id == orderId));

        public Task<ClientOnboardingOrder?> GetByExternalReferenceAsync(
            Guid partnerAccountId,
            string externalSource,
            string externalReference,
            CancellationToken cancellationToken) =>
            Task.FromResult(Orders.SingleOrDefault(order =>
                order.PartnerAccountId == partnerAccountId
                && order.ExternalSource == externalSource
                && order.ExternalReference == externalReference));

        public Task<ClientOnboardingOrder?> GetByOperationIdAsync(
            Guid operationId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Orders.SingleOrDefault(order => order.CurrentOperationId == operationId));

        public Task<IReadOnlyList<ClientOnboardingOrder>> ListByCustomerAsync(
            Guid partnerAccountId,
            Guid customerAccountId,
            int maximumCount,
            CancellationToken cancellationToken)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumCount);
            return Task.FromResult<IReadOnlyList<ClientOnboardingOrder>>(Orders
                .Where(order => order.PartnerAccountId == partnerAccountId
                    && order.CustomerAccountId == customerAccountId)
                .OrderByDescending(order => order.UpdatedAt)
                .ThenByDescending(order => order.Id)
                .Take(maximumCount)
                .ToArray());
        }

        public Task<bool> TryAddAsync(
            ClientOnboardingOrder order,
            CancellationToken cancellationToken)
        {
            if (Orders.Any(existing => existing.PartnerAccountId == order.PartnerAccountId
                && existing.ExternalSource == order.ExternalSource
                && existing.ExternalReference == order.ExternalReference))
            {
                return Task.FromResult(false);
            }

            Orders.Add(order);
            return Task.FromResult(true);
        }
    }

    private sealed class TenantPreviewRepository : IClientOnboardingTenantPreviewRepository
    {
        private readonly List<ClientOnboardingTenantPreview> _previews = [];

        public Task<ClientOnboardingTenantPreview?> GetAsync(
            Guid partnerAccountId,
            Guid previewId,
            CancellationToken cancellationToken) =>
            Task.FromResult(_previews.SingleOrDefault(preview =>
                preview.PartnerAccountId == partnerAccountId && preview.Id == previewId));

        public Task AddAsync(
            ClientOnboardingTenantPreview preview,
            CancellationToken cancellationToken)
        {
            _previews.Add(preview);
            return Task.CompletedTask;
        }
    }

    private sealed class MachineCredentialRepository : IMachineCredentialMetadataRepository
    {
        public Task<MachineCredentialMetadata?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken) =>
            Task.FromResult<MachineCredentialMetadata?>(null);

        public Task<MachineCredentialMetadata?> GetActiveByDirectionAsync(
            Guid managedEventInstanceId,
            MachineCredentialDirection direction,
            DateTimeOffset activeAt,
            CancellationToken cancellationToken) =>
            Task.FromResult<MachineCredentialMetadata?>(MachineCredentialMetadata.Create(
                Guid.CreateVersion7(),
                managedEventInstanceId,
                direction,
                "event-key",
                "machine:test",
                "fingerprint",
                ["event-management:read", "event-management:write"],
                Now.AddHours(-1),
                Now.AddHours(1)));

        public Task<IReadOnlyList<MachineCredentialMetadata>> ListByInstanceIdAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MachineCredentialMetadata>>([]);

        public Task AddAsync(
            MachineCredentialMetadata credential,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class SnapshotRepository : IInstanceSnapshotRepository
    {
        public Task<InstanceSnapshot?> GetLatestAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken) =>
            Task.FromResult<InstanceSnapshot?>(InstanceSnapshot.Create(
                Guid.CreateVersion7(),
                managedEventInstanceId,
                InstanceHealthState.Healthy,
                InstanceCompatibilityState.Compatible,
                "1.0.0",
                null,
                Now.AddMinutes(-1),
                Now.AddMinutes(-1)));

        public Task AddAsync(InstanceSnapshot snapshot, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class EventManagementClientSpy : IEventManagementClient
    {
        public int PreflightCalls { get; private set; }

        public Task<CommandResult<EventTenantProvisioningPreflight>> EvaluateTenantProvisioningPreflightAsync(
            ManagedEventInstance instance,
            EventMachineCredential credential,
            EventTenantProvisioningRequest request,
            CancellationToken cancellationToken)
        {
            PreflightCalls++;
            return Task.FromResult(CommandResult<EventTenantProvisioningPreflight>.Succeeded(new(
                1,
                instance.ManagementApiVersion!,
                instance.EventVersion!,
                instance.Id,
                instance.EventInstanceId,
                EventDeploymentMode.MultiTenant,
                "Registered",
                new string('d', 64),
                request.TenantSlug,
                true,
                true,
                [],
                new EventTenantProvisioningCapacity(100, 1, 0, 99, true, null),
                request.Plan,
                request.ApprovedModules,
                request.Domain,
                request.Branding,
                request.InitialSettings.Select(setting =>
                    new EventTenantResolvedSetting(setting.Key, setting.JsonValue, false)).ToArray(),
                request.Callback!.CorrelationId,
                Now)));
        }

        public Task<CommandResult<EventInstanceStatus>> GetStatusAsync(
            ManagedEventInstance instance,
            EventMachineCredential credential,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommandResult<EventUpgradePreflight>> GetUpgradePreflightAsync(
            ManagedEventInstance instance,
            EventMachineCredential credential,
            string targetEventVersion,
            string targetManagementApiVersion,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommandResult<EventUpgradePostflight>> GetUpgradePostflightAsync(
            ManagedEventInstance instance,
            EventMachineCredential credential,
            string expectedEventVersion,
            string expectedManagementApiVersion,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommandResult<EventManagementCapabilities>> GetCapabilitiesAsync(
            ManagedEventInstance instance,
            EventMachineCredential credential,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommandResult<EventTenantProvisioningOperation>> ProvisionTenantAsync(
            ManagedEventInstance instance,
            EventMachineCredential credential,
            EventTenantProvisioningRequest request,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommandResult<EventTenantProvisioningOperation>> GetTenantProvisioningOperationAsync(
            ManagedEventInstance instance,
            EventMachineCredential credential,
            Guid operationId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommandResult<EventTenantProvisioningOperation>> CancelTenantProvisioningOperationAsync(
            ManagedEventInstance instance,
            EventMachineCredential credential,
            Guid operationId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class ProvisioningOperationRepository(OnboardingOrderRepository onboardingOrders)
        : IProvisioningOperationRepository
    {
        private readonly List<ProvisioningOperation> _operations = [];

        public IReadOnlyList<ProvisioningOperation> Items => _operations;

        public Task<int> CountActiveAsync(CancellationToken cancellationToken) =>
            Task.FromResult(_operations.Count(IsActive));

        public Task<int> CountActiveByDeploymentAsync(
            Guid deploymentId,
            CancellationToken cancellationToken) =>
            Task.FromResult(_operations.Count(operation =>
                IsActive(operation) && operation.DeploymentId == deploymentId));

        public Task<int> GetMaximumActiveByDeploymentAsync(CancellationToken cancellationToken) =>
            Task.FromResult(_operations
                .Where(IsActive)
                .Where(operation => operation.DeploymentId.HasValue)
                .GroupBy(operation => operation.DeploymentId)
                .Select(group => group.Count())
                .DefaultIfEmpty(0)
                .Max());

        public Task<PaginatedResult<ProvisioningOperation>> ListByCustomerAsync(
            Guid customerAccountId,
            PageRequest page,
            CancellationToken cancellationToken)
        {
            var matches = _operations
                .Where(operation => operation.ClientOnboardingOrderId is { } orderId
                    && onboardingOrders.Orders.Any(order =>
                        order.Id == orderId && order.CustomerAccountId == customerAccountId))
                .OrderByDescending(operation => operation.UpdatedAt)
                .ThenBy(operation => operation.Id)
                .ToArray();
            return Task.FromResult(new PaginatedResult<ProvisioningOperation>(
                matches.Skip(page.Offset).Take(page.PageSize).ToArray(),
                page.PageNumber,
                page.PageSize,
                matches.LongLength));
        }

        public Task<ProvisioningOperation?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(_operations.SingleOrDefault(operation => operation.Id == id));

        public Task<ProvisioningOperation?> GetByIdempotencyRecordIdAsync(
            Guid idempotencyRecordId,
            CancellationToken cancellationToken) =>
            Task.FromResult(_operations.SingleOrDefault(operation =>
                operation.IdempotencyRecordId == idempotencyRecordId));

        public Task<ProvisioningOperation?> GetByDeploymentRevisionAsync(
            Guid deploymentId,
            long approvedRevision,
            CancellationToken cancellationToken) =>
            Task.FromResult<ProvisioningOperation?>(null);

        public Task<ProvisioningOperation?> GetActiveByManagedInstanceAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken) =>
            Task.FromResult<ProvisioningOperation?>(null);

        public Task<ProvisioningOperation?> GetLatestManagedInstanceLifecycleAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken) =>
            Task.FromResult<ProvisioningOperation?>(null);

        public Task<ProvisioningOperation?> GetActiveByClientOnboardingOrderAsync(
            Guid clientOnboardingOrderId,
            CancellationToken cancellationToken) =>
            Task.FromResult(_operations.SingleOrDefault(operation =>
                operation.ClientOnboardingOrderId == clientOnboardingOrderId
                && operation.Status is ProvisioningOperationStatus.Pending
                    or ProvisioningOperationStatus.Running));

        public Task<PaginatedResult<ProvisioningOperation>> ListAsync(
            IQuerySpecification<ProvisioningOperation> specification,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(ProvisioningOperation operation, CancellationToken cancellationToken)
        {
            _operations.Add(operation);
            return Task.CompletedTask;
        }

        private static bool IsActive(ProvisioningOperation operation) =>
            operation.Status is ProvisioningOperationStatus.Pending
                or ProvisioningOperationStatus.Running;
    }

    private sealed class CallbackSubscriptionRepository : ICallbackSubscriptionRepository
    {
        public Task<CallbackSubscription?> GetAsync(
            Guid partnerAccountId,
            Guid subscriptionId,
            CancellationToken cancellationToken) =>
            Task.FromResult<CallbackSubscription?>(null);

        public Task<IReadOnlyList<CallbackSubscription>> ListAsync(
            Guid partnerAccountId,
            Guid customerAccountId,
            int maximumCount,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<CallbackSubscription>>([]);

        public Task AddAsync(
            CallbackSubscription subscription,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class CallbackDeliveryRepository : IClientOnboardingCallbackDeliveryRepository
    {
        public Task<ClientOnboardingCallbackDelivery?> GetAsync(
            Guid partnerAccountId,
            Guid deliveryId,
            CancellationToken cancellationToken) =>
            Task.FromResult<ClientOnboardingCallbackDelivery?>(null);

        public Task<ClientOnboardingCallbackDelivery?> GetByEventIdAsync(
            Guid eventId,
            CancellationToken cancellationToken) =>
            Task.FromResult<ClientOnboardingCallbackDelivery?>(null);

        public Task<IReadOnlyList<ClientOnboardingCallbackDelivery>> ListByOrderAsync(
            Guid partnerAccountId,
            Guid onboardingOrderId,
            ClientOnboardingCallbackDeliveryStatus? status,
            int maximumCount,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ClientOnboardingCallbackDelivery>>([]);

        public Task<IReadOnlyList<ClientOnboardingCallbackDelivery>> ListDueAsync(
            DateTimeOffset dueAt,
            int maximumCount,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ClientOnboardingCallbackDelivery>>([]);

        public Task<ClientOnboardingCallbackDelivery?> TryClaimAsync(
            Guid id,
            string claimOwner,
            DateTimeOffset claimedAt,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken) =>
            Task.FromResult<ClientOnboardingCallbackDelivery?>(null);

        public Task AddAsync(
            ClientOnboardingCallbackDelivery delivery,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class OutboxRepository : IOutboxRepository
    {
        public Task<OutboxMessage?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<OutboxMessage?>(null);

        public Task<IReadOnlyList<OutboxMessage>> ListDueAsync(
            DateTimeOffset dueAt,
            int maximumCount,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OutboxMessage>>([]);

        public Task<OutboxMessage?> TryMarkAsProcessingAsync(
            Guid id,
            string claimOwner,
            DateTimeOffset processingAt,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<bool> MarkCompletedAsync(
            Guid id,
            string claimOwner,
            DateTimeOffset completedAt,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<bool> MarkFailedAsync(
            Guid id,
            string claimOwner,
            string redactedError,
            DateTimeOffset failedAt,
            int initialRetryDelaySeconds,
            int maxRetryDelaySeconds,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<bool> MarkDeadLetteredAsync(
            Guid id,
            string claimOwner,
            string redactedError,
            DateTimeOffset deadLetteredAt,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(OutboxMessage message, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class IdempotencyRepository : IIdempotencyRepository
    {
        private readonly List<IdempotencyRecord> _records = [];

        public Task<IdempotencyRecord?> GetAsync(
            string route,
            string actorId,
            string key,
            CancellationToken cancellationToken) =>
            Task.FromResult(_records.SingleOrDefault(record =>
                record.Route == route && record.ActorId == actorId && record.Key == key));

        public Task<bool> TryAddAsync(IdempotencyRecord record, CancellationToken cancellationToken)
        {
            if (_records.Any(existing => existing.Route == record.Route
                && existing.ActorId == record.ActorId
                && existing.Key == record.Key))
            {
                return Task.FromResult(false);
            }

            _records.Add(record);
            return Task.FromResult(true);
        }

        public Task<bool> CompleteAsync(
            Guid id,
            int statusCode,
            string? result,
            DateTimeOffset completedAt,
            CancellationToken cancellationToken) =>
            RecordAsync(id, record => record.Complete(statusCode, result, completedAt));

        public Task<bool> FailAsync(
            Guid id,
            int statusCode,
            string? result,
            DateTimeOffset completedAt,
            CancellationToken cancellationToken) =>
            RecordAsync(id, record => record.Fail(statusCode, result, completedAt));

        private Task<bool> RecordAsync(Guid id, Action<IdempotencyRecord> apply)
        {
            var record = _records.SingleOrDefault(value => value.Id == id);
            if (record is null)
            {
                return Task.FromResult(false);
            }

            apply(record);
            return Task.FromResult(true);
        }
    }

    private sealed class AuditWriter : IAuditWriter
    {
        public List<AuditEntry> Entries { get; } = [];

        public Task AppendAsync(AuditEntry auditEntry, CancellationToken cancellationToken)
        {
            Entries.Add(auditEntry);
            return Task.CompletedTask;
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

    private sealed class MachineActor(
        Guid partnerAccountId,
        IReadOnlySet<string>? scopes = null) : ICurrentActor
    {
        public bool IsAuthenticated => true;
        public CurrentActorKind Kind => CurrentActorKind.PartnerMachine;
        public string? Subject => "partner-machine";
        public Guid? PartnerAccountId => partnerAccountId;
        public IReadOnlySet<string> Roles { get; } = new HashSet<string>();
        public IReadOnlySet<string> Scopes { get; } = scopes ?? new HashSet<string>();
        public Guid? SupportGrantId => null;
    }

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }

    private sealed class FixedRequestContext : IRequestContext
    {
        public string CorrelationId => "correlation-001";
    }

    private sealed class UuidGenerator : IUuidGenerator
    {
        public Guid New() => Guid.CreateVersion7();
    }
}
