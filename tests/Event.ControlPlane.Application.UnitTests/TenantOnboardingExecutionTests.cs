// ABOUTME: Verifies Event-only tenant onboarding execution, polling, and exactly-once binding completion.
// ABOUTME: Uses call-count spies to prove the workflow never invokes Coolify and cannot bind before Event success.

using System.Reflection;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Features.Onboarding;
using Event.ControlPlane.Application.Features.Operations;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Messaging;
using Event.ControlPlane.Domain.Observability;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Operations;
using Event.ControlPlane.Domain.Registration;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class TenantOnboardingExecutionTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 7, 12, 18, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task EventCompletion_CreatesOneBindingWithoutCoolifyCall()
    {
        var fixture = CreateFixture();

        await fixture.ProcessAsync();
        await fixture.ProcessAsync();
        await fixture.ProcessAsync();
        await Assert.That(fixture.Bindings.Items).IsEmpty();

        fixture.Clock.Advance(TimeSpan.FromSeconds(5));
        await fixture.ProcessAsync();
        var duplicate = await fixture.Processor.TryProcessNextAsync(
            "tenant-worker",
            fixture.Settings,
            CancellationToken.None);

        await Assert.That(fixture.Order.State).IsEqualTo(ClientOnboardingOrderState.Completed);
        await Assert.That(fixture.Operation.Status).IsEqualTo(ProvisioningOperationStatus.Succeeded);
        await Assert.That(fixture.Bindings.Items).HasSingleItem();
        await Assert.That(fixture.Bindings.Items[0].EventTenantId).IsEqualTo(Id(50));
        await Assert.That(fixture.EventClient.PreflightCalls).IsEqualTo(1);
        await Assert.That(fixture.EventClient.ScheduleCalls).IsEqualTo(1);
        await Assert.That(fixture.EventClient.StatusCalls).IsEqualTo(2);
        await Assert.That(fixture.CoolifyProxy.Calls).IsEqualTo(0);
        await Assert.That(duplicate).IsFalse();
    }

    [Test]
    public async Task ScheduleCommitCrash_ReclaimAndCancellationRequireManualReconciliationWithoutRedispatch()
    {
        var fixture = CreateFixture(crashAfterSchedule: true);

        await fixture.ProcessAsync();
        await Assert.That(async () => await fixture.ProcessAsync())
            .Throws<SimulatedProcessCrashException>();
        fixture.Operation.RequestCancellation(fixture.Clock.UtcNow);
        fixture.Clock.Advance(TimeSpan.FromMinutes(1).Add(TimeSpan.FromSeconds(1)));

        await fixture.ProcessAsync();
        var duplicate = await fixture.Processor.TryProcessNextAsync(
            "tenant-worker",
            fixture.Settings,
            CancellationToken.None);

        await Assert.That(fixture.EventClient.ScheduleCalls).IsEqualTo(1);
        await Assert.That(fixture.Order.EventTenantProvisioningOperationId).IsNull();
        await Assert.That(fixture.Bindings.Items).IsEmpty();
        await Assert.That(fixture.Order.State).IsEqualTo(ClientOnboardingOrderState.Failed);
        await Assert.That(fixture.Operation.Status).IsEqualTo(ProvisioningOperationStatus.Failed);
        await Assert.That(fixture.Operation.ReconciliationStatus)
            .IsEqualTo(OperationReconciliationStatus.Drifted);
        await Assert.That(fixture.Operation.TerminalErrorCode)
            .IsEqualTo("event_tenant_schedule_effect_ambiguous");
        await Assert.That(fixture.Operation.Attempts.Count(attempt =>
                attempt.Step == ProvisioningOperationSteps.ScheduleTenantProvisioning))
            .IsEqualTo(1);
        await Assert.That(fixture.Operation.Attempts.Single(attempt =>
                attempt.Step == ProvisioningOperationSteps.ScheduleTenantProvisioning).Status)
            .IsEqualTo(OperationAttemptStatus.Abandoned);
        await Assert.That(fixture.Order.Events[^1].Code)
            .IsEqualTo("event_tenant_schedule_effect_ambiguous");
        await Assert.That(duplicate).IsFalse();
    }

    private static Fixture CreateFixture(bool crashAfterSchedule = false)
    {
        var partnerId = Id(1);
        var customerId = Id(2);
        var customer = CustomerAccount.Create(
            customerId,
            partnerId,
            "Customer",
            "customer-001",
            "partner-reference",
            Now.AddMinutes(-21));
        var profile = CustomerProvisioningProfileRevision.CreateDraft(
            Id(3),
            partnerId,
            customerId,
            1,
            CustomerProvisioningProfile.ForTenantInExistingInstance(
                100,
                EventTenantProvisioningDefaults.Create(
                    "community",
                    Id(4),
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
                [EventModulePolicy.Create("events.core")]),
            "operator",
            Now.AddMinutes(-20));
        profile.Approve(profile.ProfileHash, "operator", Now.AddMinutes(-19));
        var instance = ManagedEventInstance.CreateAdopted(
            Id(5),
            customerId,
            "Shared Event",
            EventDeploymentMode.MultiTenant,
            ManagedEventEnvironment.Production,
            new Uri("https://shared.example.test"),
            Now.AddMinutes(-10));
        instance.Register(
            new Uri("https://shared.example.test/api/management"),
            Id(7),
            "1.0.0",
            "1.0",
            Id(8),
            new string('f', 64),
            Now.AddMinutes(-9));
        instance.RecordCompatibility(
            "1.0.0",
            InstanceCompatibilityState.Compatible,
            Now.AddMinutes(-8));

        var requestHash = new string('a', 64);
        var tenant = new ClientTenantProvisioningInput(
            "Customer Community",
            "customer-community",
            new EventTenantAdministrator(
                null,
                new EventTenantAdministratorInvitation(
                    "admin@example.test",
                    "Admin",
                    "User",
                    "Customer Admin")));
        var tenantProvisioning = new ClientOnboardingTenantProvisioning();
        var eventRequest = tenantProvisioning.BuildRequest(customerId, profile, tenant, requestHash);
        var preflight = Preflight(instance, eventRequest);
        var evidence = tenantProvisioning.Canonicalize(
            instance.Id,
            requestHash,
            profile.ProfileHash,
            preflight);
        var preview = ClientOnboardingTenantPreview.Create(
            Id(9),
            partnerId,
            customerId,
            profile.Id,
            profile.ProfileHash,
            instance.Id,
            instance.EventInstanceId!.Value,
            requestHash,
            ClientOnboardingRequestCanonicalizer.CanonicalizeTenantIntent(tenant),
            preflight.NormalizedRequestHash,
            evidence.Json,
            evidence.PreflightHash,
            evidence.PolicyEvidenceHash,
            evidence.PreviewHash,
            instance.EventVersion!,
            instance.ManagementApiVersion!,
            "Registered",
            preflight.CorrelationId!,
            Now.AddMinutes(-2),
            Now.AddMinutes(8),
            Now.AddMinutes(-2));
        var order = ClientOnboardingOrder.Create(
            Id(10),
            partnerId,
            customerId,
            "erp",
            "order-001",
            ClientFulfillmentSelection.ForTenantInExistingInstance(
                instance.Id,
                EventDeploymentMode.MultiTenant),
            profile.Id,
            new ClientOnboardingExecutionBinding(
                preview.Id,
                preview.ProfileHash,
                preview.PreflightHash,
                preview.PreviewHash),
            requestHash,
            "partner-machine",
            Now.AddMinutes(-1));
        order.MarkPreviewed(Now.AddMinutes(-1));
        order.AwaitApproval(Now.AddMinutes(-1));
        order.Approve(Now.AddMinutes(-1));
        var operation = ProvisioningOperation.CreateTenantOnboarding(
            Id(11),
            order.Id,
            profile.Revision,
            order.RequestHash,
            order.PreviewHash!,
            Id(12),
            "correlation-001",
            Now);
        order.StartExecution(operation.Id, Now);

        var clock = new MutableClock(Now);
        var bindings = new BindingRepository();
        IUnitOfWork unitOfWork;
        Action? afterSchedule;
        if (crashAfterSchedule)
        {
            var crashUnitOfWork = new CrashAfterScheduleUnitOfWork();
            unitOfWork = crashUnitOfWork;
            afterSchedule = crashUnitOfWork.Arm;
        }
        else
        {
            unitOfWork = new ImmediateUnitOfWork();
            afterSchedule = null;
        }

        var eventClient = new EventManagementClientSpy(
            preflight with { AssessedAt = Now },
            eventRequest,
            afterSchedule);
        var coolify = DispatchProxy.Create<ICoolifyClient, CallCountingProxy>();
        var coolifyProxy = (CallCountingProxy)(object)coolify;
        var processor = new ProvisioningOperationProcessor(
            new LeaseManager(operation),
            new OperationRepository(operation),
            Throwing<IDeploymentProviderResourceRepository>(),
            Throwing<IEventDeploymentRepository>(),
            Throwing<IEventDeploymentRevisionRepository>(),
            new ManagedInstanceRepository(instance),
            Throwing<IManagedInstanceProviderResourceBindingRepository>(),
            Throwing<IInfrastructureConnectionRepository>(),
            coolify,
            Throwing<IEventStackManifestBuilder>(),
            new DeploymentSpecificationCanonicalizer(),
            unitOfWork,
            new AuditWriter(),
            new UuidGenerator(),
            clock,
            new OnboardingOrderRepository(order),
            WebhookPublicationTestFactory.CreateEnqueuer(),
            new PreviewRepository(preview),
            new ProfileRepository(profile),
            bindings,
            new CredentialRepository(instance.Id),
            new SnapshotRepository(instance.Id),
            eventClient,
            tenantProvisioning,
            customerAccounts: new CustomerRepository(customer),
            commercialAttributions: new InMemoryCommercialAttributionRepository());
        return new(
            processor,
            operation,
            order,
            bindings,
            eventClient,
            coolifyProxy,
            clock,
            new ProvisioningExecutionSettings(
                TimeSpan.FromMinutes(1),
                TimeSpan.FromSeconds(1),
                TimeSpan.FromMinutes(1)));
    }

    private static EventTenantProvisioningPreflight Preflight(
        ManagedEventInstance instance,
        EventTenantProvisioningRequest request) =>
        new(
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
            Now.AddMinutes(-2));

    private static T Throwing<T>() where T : class =>
        DispatchProxy.Create<T, ThrowingProxy>();

    private static Guid Id(int suffix) =>
        Guid.Parse($"01982222-0000-7000-8000-{suffix:D12}");

    private sealed record Fixture(
        ProvisioningOperationProcessor Processor,
        ProvisioningOperation Operation,
        ClientOnboardingOrder Order,
        BindingRepository Bindings,
        EventManagementClientSpy EventClient,
        CallCountingProxy CoolifyProxy,
        MutableClock Clock,
        ProvisioningExecutionSettings Settings)
    {
        public async Task ProcessAsync()
        {
            var processed = await Processor.TryProcessNextAsync(
                "tenant-worker",
                Settings,
                CancellationToken.None);
            await Assert.That(processed).IsTrue();
        }
    }

    private sealed class LeaseManager(ProvisioningOperation operation) : IOperationLeaseManager
    {
        public Task<ProvisioningOperation?> TryClaimNextAsync(
            string leaseOwner,
            DateTimeOffset claimedAt,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken)
        {
            if (operation.Status is ProvisioningOperationStatus.Succeeded
                or ProvisioningOperationStatus.Failed
                or ProvisioningOperationStatus.Cancelled
                || operation.NextAttemptAt > claimedAt)
            {
                return Task.FromResult<ProvisioningOperation?>(null);
            }

            operation.AcquireLease(leaseOwner, claimedAt, leaseDuration);
            return Task.FromResult<ProvisioningOperation?>(operation);
        }

        public Task<bool> HeartbeatAsync(
            Guid operationId,
            string leaseOwner,
            DateTimeOffset heartbeatAt,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken) =>
            Task.FromResult(true);

        public Task<bool> ReleaseAsync(
            Guid operationId,
            string leaseOwner,
            DateTimeOffset releasedAt,
            CancellationToken cancellationToken) =>
            Task.FromResult(true);
    }

    private sealed class EventManagementClientSpy(
        EventTenantProvisioningPreflight preflight,
        EventTenantProvisioningRequest expectedRequest,
        Action? afterSchedule = null) : IEventManagementClient
    {
        public int PreflightCalls { get; private set; }
        public int ScheduleCalls { get; private set; }
        public int StatusCalls { get; private set; }

        public Task<CommandResult<EventTenantProvisioningPreflight>> EvaluateTenantProvisioningPreflightAsync(
            ManagedEventInstance instance,
            EventMachineCredential credential,
            EventTenantProvisioningRequest request,
            CancellationToken cancellationToken)
        {
            PreflightCalls++;
            return Task.FromResult(CommandResult<EventTenantProvisioningPreflight>.Succeeded(preflight));
        }

        public Task<CommandResult<EventTenantProvisioningOperation>> ProvisionTenantAsync(
            ManagedEventInstance instance,
            EventMachineCredential credential,
            EventTenantProvisioningRequest request,
            CancellationToken cancellationToken)
        {
            ScheduleCalls++;
            afterSchedule?.Invoke();
            return Task.FromResult(CommandResult<EventTenantProvisioningOperation>.Succeeded(
                Operation(EventTenantProvisioningStatus.Pending)));
        }

        public Task<CommandResult<EventTenantProvisioningOperation>> GetTenantProvisioningOperationAsync(
            ManagedEventInstance instance,
            EventMachineCredential credential,
            Guid operationId,
            CancellationToken cancellationToken)
        {
            StatusCalls++;
            return Task.FromResult(CommandResult<EventTenantProvisioningOperation>.Succeeded(
                Operation(StatusCalls == 1
                    ? EventTenantProvisioningStatus.Pending
                    : EventTenantProvisioningStatus.Succeeded)));
        }

        private EventTenantProvisioningOperation Operation(EventTenantProvisioningStatus status) =>
            new(
                Id(40),
                expectedRequest.ExternalRequestId,
                expectedRequest.ExternalCustomerReference,
                expectedRequest.TenantSlug,
                status,
                status == EventTenantProvisioningStatus.Succeeded ? Id(50) : null,
                status == EventTenantProvisioningStatus.Succeeded ? Id(51) : null,
                null,
                expectedRequest.Callback!.CorrelationId,
                status == EventTenantProvisioningStatus.Pending,
                Now,
                status == EventTenantProvisioningStatus.Succeeded ? Now : null,
                status == EventTenantProvisioningStatus.Succeeded ? Now : null,
                null,
                null);

        public Task<CommandResult<EventInstanceStatus>> GetStatusAsync(
            ManagedEventInstance instance,
            EventMachineCredential credential,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<CommandResult<EventUpgradePreflight>> GetUpgradePreflightAsync(
            ManagedEventInstance instance, EventMachineCredential credential, string targetEventVersion,
            string targetManagementApiVersion, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<CommandResult<EventUpgradePostflight>> GetUpgradePostflightAsync(
            ManagedEventInstance instance, EventMachineCredential credential, string expectedEventVersion,
            string expectedManagementApiVersion, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<CommandResult<EventManagementCapabilities>> GetCapabilitiesAsync(
            ManagedEventInstance instance, EventMachineCredential credential,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<CommandResult<EventTenantProvisioningOperation>> CancelTenantProvisioningOperationAsync(
            ManagedEventInstance instance, EventMachineCredential credential, Guid operationId,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class BindingRepository : IManagedTenantBindingRepository
    {
        public List<ManagedTenantBinding> Items { get; } = [];
        public Task<ManagedTenantBinding?> GetAsync(
            Guid partnerAccountId, Guid bindingId, CancellationToken cancellationToken) =>
            Task.FromResult(Items.SingleOrDefault(item =>
                item.PartnerAccountId == partnerAccountId && item.Id == bindingId));
        public Task<ManagedTenantBinding?> GetByProvisioningOperationAsync(
            Guid provisioningOperationId, CancellationToken cancellationToken) =>
            Task.FromResult(Items.SingleOrDefault(item =>
                item.ProvisioningOperationId == provisioningOperationId));
        public Task AddAsync(ManagedTenantBinding binding, CancellationToken cancellationToken)
        {
            Items.Add(binding);
            return Task.CompletedTask;
        }
    }

    private sealed class OperationRepository(ProvisioningOperation operation)
        : IProvisioningOperationRepository
    {
        public Task<ProvisioningOperation?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken) =>
            Task.FromResult<ProvisioningOperation?>(operation.Id == id ? operation : null);

        public Task<int> CountActiveAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<int> CountActiveByDeploymentAsync(
            Guid deploymentId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<int> GetMaximumActiveByDeploymentAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<PaginatedResult<ProvisioningOperation>> ListByCustomerAsync(
            Guid customerAccountId,
            PageRequest page,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<ProvisioningOperation?> GetByIdempotencyRecordIdAsync(
            Guid idempotencyRecordId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<ProvisioningOperation?> GetByDeploymentRevisionAsync(
            Guid deploymentId,
            long approvedRevision,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<ProvisioningOperation?> GetActiveByManagedInstanceAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<ProvisioningOperation?> GetLatestManagedInstanceLifecycleAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<PaginatedResult<ProvisioningOperation>> ListAsync(
            Specifications.IQuerySpecification<ProvisioningOperation> specification,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task AddAsync(
            ProvisioningOperation value,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class CustomerRepository(CustomerAccount customer) : ICustomerAccountRepository
    {
        public Task<int> CountActiveAsync(
            Guid partnerAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(customer.PartnerAccountId == partnerAccountId
                && customer.Status == AccountStatus.Active
                    ? 1
                    : 0);

        public Task<CustomerAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<CustomerAccount?>(customer.Id == id ? customer : null);

        public Task<PaginatedResult<CustomerAccount>> ListAsync(
            Specifications.IQuerySpecification<CustomerAccount> specification,
            CancellationToken cancellationToken)
        {
            var page = specification.Page ?? new PageRequest();
            var matches = specification.Criteria is null
                || specification.Criteria.Compile()(customer)
                    ? new[] { customer }
                    : [];
            return Task.FromResult(new PaginatedResult<CustomerAccount>(
                matches.Skip(page.Offset).Take(page.PageSize).ToArray(),
                page.PageNumber,
                page.PageSize,
                matches.LongLength));
        }

        public Task AddAsync(CustomerAccount value, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class OnboardingOrderRepository(ClientOnboardingOrder order)
        : IClientOnboardingOrderRepository
    {
        public Task<int> CountActiveByCustomerAsync(
            Guid partnerAccountId,
            Guid customerAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(order.PartnerAccountId == partnerAccountId
                && order.CustomerAccountId == customerAccountId
                && order.State is not ClientOnboardingOrderState.Completed
                    and not ClientOnboardingOrderState.Failed
                    and not ClientOnboardingOrderState.Cancelled
                        ? 1
                        : 0);

        public Task<ClientOnboardingOrder?> GetByOperationIdAsync(
            Guid operationId, CancellationToken cancellationToken) =>
            Task.FromResult<ClientOnboardingOrder?>(order.CurrentOperationId == operationId ? order : null);
        public Task<ClientOnboardingOrder?> GetAsync(
            Guid partnerAccountId, Guid orderId, CancellationToken cancellationToken) =>
            Task.FromResult<ClientOnboardingOrder?>(
                order.PartnerAccountId == partnerAccountId && order.Id == orderId ? order : null);
        public Task<ClientOnboardingOrder?> GetByExternalReferenceAsync(
            Guid partnerAccountId, string externalSource, string externalReference,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<ClientOnboardingOrder>> ListByCustomerAsync(
            Guid partnerAccountId,
            Guid customerAccountId,
            int maximumCount,
            CancellationToken cancellationToken)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumCount);
            return Task.FromResult<IReadOnlyList<ClientOnboardingOrder>>(
                order.PartnerAccountId == partnerAccountId
                && order.CustomerAccountId == customerAccountId
                    ? [order]
                    : []);
        }
        public Task<bool> TryAddAsync(ClientOnboardingOrder value, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class PreviewRepository(ClientOnboardingTenantPreview preview)
        : IClientOnboardingTenantPreviewRepository
    {
        public Task<ClientOnboardingTenantPreview?> GetAsync(
            Guid partnerAccountId, Guid previewId, CancellationToken cancellationToken) =>
            Task.FromResult<ClientOnboardingTenantPreview?>(
                preview.PartnerAccountId == partnerAccountId && preview.Id == previewId ? preview : null);
        public Task AddAsync(ClientOnboardingTenantPreview value, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class ProfileRepository(CustomerProvisioningProfileRevision profile)
        : ICustomerProvisioningProfileRevisionRepository
    {
        public Task<int> CountByCustomerAsync(
            Guid partnerAccountId,
            Guid customerAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(profile.PartnerAccountId == partnerAccountId
                && profile.CustomerAccountId == customerAccountId
                    ? 1
                    : 0);

        public Task<CustomerProvisioningProfileRevision?> GetByIdAsync(
            Guid partnerAccountId, Guid customerAccountId, Guid id,
            CancellationToken cancellationToken) =>
            Task.FromResult<CustomerProvisioningProfileRevision?>(
                profile.PartnerAccountId == partnerAccountId
                && profile.CustomerAccountId == customerAccountId
                && profile.Id == id ? profile : null);
        public Task<CustomerProvisioningProfileRevision?> GetAsync(
            Guid partnerAccountId, Guid customerAccountId, long revision,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<CustomerProvisioningProfileRevision?> GetLatestAsync(
            Guid partnerAccountId, Guid customerAccountId,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<CustomerProvisioningProfileRevision>> ListAsync(
            Guid partnerAccountId, Guid customerAccountId,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> TryAddAsync(
            CustomerProvisioningProfileRevision revision,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class ManagedInstanceRepository(ManagedEventInstance instance)
        : IManagedEventInstanceRepository
    {
        public Task<int> CountByCustomerAsync(
            Guid customerAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(instance.CustomerAccountId == customerAccountId ? 1 : 0);

        public Task<int> CountActiveByCustomerAsync(
            Guid customerAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(instance.CustomerAccountId == customerAccountId
                && instance.RegistrationState != InstanceRegistrationState.Revoked
                    ? 1
                    : 0);

        public Task<ManagedEventInstance?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<ManagedEventInstance?>(instance.Id == id ? instance : null);
        public Task<ManagedEventInstance?> GetByDeploymentIdAsync(
            Guid deploymentId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ManagedEventInstance?> GetByPublicEndpointAsync(
            Uri publicEndpoint, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PaginatedResult<ManagedEventInstance>> ListAsync(
            Specifications.IQuerySpecification<ManagedEventInstance> specification,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task AddAsync(ManagedEventInstance value, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class CredentialRepository(Guid instanceId) : IMachineCredentialMetadataRepository
    {
        private readonly MachineCredentialMetadata _credential = MachineCredentialMetadata.Create(
            Id(30), instanceId, MachineCredentialDirection.ControlPlaneToEvent, "event-key", "machine:test",
            "fingerprint", ["event-management:read", "event-management:write"],
            Now.AddHours(-1), Now.AddHours(1));
        public Task<MachineCredentialMetadata?> GetActiveByDirectionAsync(
            Guid managedEventInstanceId, MachineCredentialDirection direction, DateTimeOffset activeAt,
            CancellationToken cancellationToken) => Task.FromResult<MachineCredentialMetadata?>(_credential);
        public Task<MachineCredentialMetadata?> GetByIdAsync(
            Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<MachineCredentialMetadata>> ListByInstanceIdAsync(
            Guid managedEventInstanceId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task AddAsync(MachineCredentialMetadata value, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class SnapshotRepository(Guid instanceId) : IInstanceSnapshotRepository
    {
        private readonly InstanceSnapshot _snapshot = InstanceSnapshot.Create(
            Id(31), instanceId, InstanceHealthState.Healthy, InstanceCompatibilityState.Compatible,
            "1.0.0", null, Now.AddMinutes(-1), Now.AddMinutes(-1));
        public Task<InstanceSnapshot?> GetLatestAsync(
            Guid managedEventInstanceId, CancellationToken cancellationToken) =>
            Task.FromResult<InstanceSnapshot?>(_snapshot);
        public Task AddAsync(InstanceSnapshot snapshot, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class ImmediateUnitOfWork : IUnitOfWork
    {
        public Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation, CancellationToken cancellationToken) =>
            operation(cancellationToken);
        public Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken) =>
            operation(cancellationToken);
    }

    private sealed class CrashAfterScheduleUnitOfWork : IUnitOfWork
    {
        private bool _armed;

        public void Arm() => _armed = true;

        public Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken)
        {
            ThrowIfArmed();
            return operation(cancellationToken);
        }

        public Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken)
        {
            ThrowIfArmed();
            return operation(cancellationToken);
        }

        private void ThrowIfArmed()
        {
            if (!_armed)
            {
                return;
            }

            _armed = false;
            throw new SimulatedProcessCrashException();
        }
    }

    private sealed class SimulatedProcessCrashException : Exception;

    private sealed class AuditWriter : IAuditWriter
    {
        public Task AppendAsync(AuditEntry auditEntry, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class MutableClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow { get; private set; } = now;
        public void Advance(TimeSpan duration) => UtcNow = UtcNow.Add(duration);
    }

    private sealed class UuidGenerator : IUuidGenerator
    {
        public Guid New() => Guid.CreateVersion7();
    }

    public class ThrowingProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            throw new NotSupportedException(targetMethod?.Name);
    }

    public class CallCountingProxy : DispatchProxy
    {
        public int Calls { get; private set; }
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls++;
            throw new NotSupportedException(targetMethod?.Name);
        }
    }
}
