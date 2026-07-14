// ABOUTME: Verifies existing-instance adoption, partner isolation, and read-only Coolify resource binding.
// ABOUTME: Proves adopted instances have no fake deployment and provider mutations are never invoked.

using System.Security.Cryptography;
using System.Reflection;
using System.Text;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Features.Operations;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Messaging;
using Event.ControlPlane.Domain.Observability;
using Event.ControlPlane.Domain.Operations;
using Event.ControlPlane.Domain.Registration;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class ManagedEventInstanceFeatureTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 7, 11, 22, 30, 0, TimeSpan.Zero);
    private static readonly Guid PartnerId =
        Guid.Parse("01980b25-6400-7000-8000-000000000001");
    private static readonly Guid CustomerId =
        Guid.Parse("01980b25-6400-7000-8000-000000000002");
    private static readonly Guid InstanceId =
        Guid.Parse("01980b25-6400-7000-8000-000000000003");
    private static readonly Guid ConnectionId =
        Guid.Parse("01980b25-6400-7000-8000-000000000004");

    [Test]
    public async Task AdoptExistingSingleTenant_CreatesInstanceWithoutDeployment()
    {
        var partner = PartnerAccount.Create(PartnerId, "ISLAMU", Now);
        var customer = CustomerAccount.Create(CustomerId, PartnerId, "ISLAMU", null, null, Now);
        var instances = new StubManagedInstanceRepository();
        var audits = new RecordingAuditWriter();
        var partners = new StubPartnerRepository(partner);
        var customers = new StubCustomerRepository(customer);
        var handler = new AdoptExistingEventInstanceCommandHandler(
            new ActivePartnerManagedInstanceAccess(
                partners,
                customers,
                instances,
                new StubInfrastructureRepository(null)),
            partners,
            customers,
            instances,
            CapacityPolicyTestFixtures.Create(
                partners,
                customers,
                managedInstances: instances),
            new ImmediateUnitOfWork(),
            new SequenceUuidGenerator(
                InstanceId,
                Guid.Parse("01980b25-6400-7000-8000-000000000005"),
                Guid.Parse("01980b25-6400-7000-8000-000000000006")),
            new FixedClock(Now.AddMinutes(1)),
            new HumanActor(),
            new FixedRequestContext(),
            audits,
            new InMemoryCommercialAttributionRepository());

        var result = await handler.Handle(
            new AdoptExistingEventInstanceCommand(
                CustomerId,
                "ISLAMU Event Production",
                EventDeploymentMode.SingleTenant,
                ManagedEventEnvironment.Production,
                new Uri("https://events.islamu.example")),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value!.Id).IsEqualTo(InstanceId);
        await Assert.That(result.Value.DeploymentId).IsNull();
        await Assert.That(result.Value.Origin).IsEqualTo(ManagedEventInstanceOrigin.Adopted);
        await Assert.That(result.Value.EventDeploymentMode).IsEqualTo(EventDeploymentMode.SingleTenant);
        await Assert.That(audits.Entries).HasSingleItem();
    }

    [Test]
    public async Task GetManagedInstance_HidesAnotherPartnersCustomer()
    {
        var partner = PartnerAccount.Create(PartnerId, "Active Partner", Now);
        var otherPartnerId = Guid.Parse("01980b25-6400-7000-8000-000000000006");
        var customer = CustomerAccount.Create(CustomerId, otherPartnerId, "Other", null, null, Now);
        var instance = ManagedEventInstance.CreateAdopted(
            InstanceId,
            CustomerId,
            "Other Event",
            EventDeploymentMode.SingleTenant,
            ManagedEventEnvironment.Production,
            new Uri("https://other.example"),
            Now);
        var instances = new StubManagedInstanceRepository(instance);
        var operations = new RecordingProvisioningOperationRepository(instances);
        var handler = new GetManagedEventInstanceQueryHandler(
            Access(partner, customer, instances),
            new StubBindingRepository(),
            new EmptyChallengeRepository(),
            new EmptyMachineCredentialRepository(),
            new EmptyInstanceSnapshotRepository(),
            operations,
            new FixedClock(Now),
            new ManagedInstanceLifecycleSafetyEvaluator(
                operations,
                new EmptyIncidentRepository()));

        var result = await handler.Handle(
            new GetManagedEventInstanceQuery(InstanceId),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("managed_event_instance_not_found");
    }

    [Test]
    public async Task BindExistingCoolifyResources_UsesDiscoveryOnlyAndPersistsPreExistingReferences()
    {
        var partner = PartnerAccount.Create(PartnerId, "ISLAMU", Now);
        var customer = CustomerAccount.Create(CustomerId, PartnerId, "ISLAMU", null, null, Now);
        var instance = ManagedEventInstance.CreateAdopted(
            InstanceId,
            CustomerId,
            "ISLAMU Event Production",
            EventDeploymentMode.SingleTenant,
            ManagedEventEnvironment.Production,
            new Uri("https://events.islamu.example"),
            Now);
        var connection = InfrastructureConnection.CreateCoolify(
            ConnectionId,
            PartnerId,
            new Uri("https://coolify.example"),
            "team-1",
            "credential-reference",
            [CoolifyTokenPermission.Read],
            Now);
        connection.RecordSuccessfulValidation(
            "4.1.2",
            CoolifyCapabilityNames.SnapshotVersion,
            [
                CoolifyCapabilityNames.TeamRead,
                CoolifyCapabilityNames.ProjectsRead,
                CoolifyCapabilityNames.EnvironmentsRead,
                CoolifyCapabilityNames.ServicesRead,
                CoolifyCapabilityNames.ServersRead
            ],
            Now.AddMinutes(1));
        var instances = new StubManagedInstanceRepository(instance);
        var bindings = new StubBindingRepository();
        var coolify = new DiscoveryOnlyCoolifyClient();
        var handler = new BindExistingCoolifyResourcesCommandHandler(
            Access(partner, customer, instances, connection),
            bindings,
            coolify,
            new ImmediateUnitOfWork(),
            new SequenceUuidGenerator(
                Guid.Parse("01980b25-6400-7000-8000-000000000007"),
                Guid.Parse("01980b25-6400-7000-8000-000000000008"),
                Guid.Parse("01980b25-6400-7000-8000-000000000009"),
                Guid.Parse("01980b25-6400-7000-8000-00000000000a"),
                Guid.Parse("01980b25-6400-7000-8000-00000000000b")),
            new FixedClock(Now.AddMinutes(2)),
            new HumanActor(),
            new FixedRequestContext(),
            new RecordingAuditWriter());

        var result = await handler.Handle(
            new BindExistingCoolifyResourcesCommand(
                InstanceId,
                ConnectionId,
                "server-uuid",
                "project-uuid",
                "environment-uuid",
                "service-uuid"),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value!).Count().IsEqualTo(4);
        await Assert.That(bindings.Values.Select(value => value.Ownership).Distinct())
            .IsEquivalentTo([ProviderResourceOwnership.PreExisting]);
        await Assert.That(coolify.MutationCalls).IsEqualTo(0);
    }

    [Test]
    public async Task RedeployManagedInstance_ReplaysOneDurableOperationForTheSameIdempotencyKey()
    {
        var partner = PartnerAccount.Create(PartnerId, "ISLAMU", Now);
        var customer = CustomerAccount.Create(CustomerId, PartnerId, "ISLAMU", null, null, Now);
        var instance = ManagedEventInstance.CreateAdopted(
            InstanceId,
            CustomerId,
            "ISLAMU Event Production",
            EventDeploymentMode.SingleTenant,
            ManagedEventEnvironment.Production,
            new Uri("https://events.islamu.example"),
            Now);
        instance.Register(
            new Uri("https://events.islamu.example/api/management"),
            Guid.Parse("01980b25-6400-7000-8000-000000000017"),
            "1.0.0",
            "1.0",
            Guid.Parse("01980b25-6400-7000-8000-000000000018"),
            new string('a', 64),
            Now.AddMinutes(1));
        var connection = InfrastructureConnection.CreateCoolify(
            ConnectionId,
            PartnerId,
            new Uri("https://coolify.example"),
            "team-1",
            "credential-reference",
            [CoolifyTokenPermission.Read, CoolifyTokenPermission.Deploy],
            Now);
        connection.RecordSuccessfulValidation(
            "4.1.2",
            CoolifyCapabilityNames.SnapshotVersion,
            [
                CoolifyCapabilityNames.TeamRead,
                CoolifyCapabilityNames.ServicesRestart,
                CoolifyCapabilityNames.ServicesRedeploy
            ],
            Now.AddMinutes(1));
        var instances = new StubManagedInstanceRepository(instance);
        var bindings = new StubBindingRepository();
        await bindings.AddAsync(
            ManagedInstanceProviderResourceBinding.Create(
                Guid.Parse("01980b25-6400-7000-8000-000000000019"),
                InstanceId,
                ConnectionId,
                ManagedInstanceProviderResourceKind.Service,
                ManagedInstanceProviderResourceRole.Runtime,
                "service-uuid",
                ProviderResourceOwnership.CreatedByControlPlane,
                Guid.Parse("01980b25-6400-7000-8000-00000000001a"),
                Now.AddMinutes(1)),
            CancellationToken.None);
        var operations = new RecordingProvisioningOperationRepository(instances);
        var idempotencyRecords = new InMemoryIdempotencyRepository();
        var ids = new SequenceUuidGenerator(
            Guid.Parse("01980b25-6400-7000-8000-000000000020"),
            Guid.Parse("01980b25-6400-7000-8000-000000000021"),
            Guid.Parse("01980b25-6400-7000-8000-000000000022"),
            Guid.Parse("01980b25-6400-7000-8000-000000000023"));
        var clock = new FixedClock(Now.AddMinutes(2));
        var audits = new RecordingAuditWriter();
        var partners = new StubPartnerRepository(partner);
        var customers = new StubCustomerRepository(customer);
        var connections = new StubInfrastructureRepository(connection);
        var handler = new ManagedEventInstanceOperationCommandHandler(
            new ActivePartnerManagedInstanceAccess(
                partners,
                customers,
                instances,
                connections),
            partners,
            customers,
            instances,
            connections,
            bindings,
            operations,
            CapacityPolicyTestFixtures.Create(
                partners,
                customers,
                managedInstances: instances,
                operations: operations),
            new IdempotencyService(idempotencyRecords, clock, ids),
            new ImmediateUnitOfWork(),
            audits,
            new HumanActor(),
            new FixedRequestContext(),
            ids,
            clock,
            new ManagedInstanceLifecycleSafetyEvaluator(
                operations,
                new EmptyIncidentRepository()));
        var query = new GetManagedEventInstanceQueryHandler(
            Access(partner, customer, instances, connection),
            bindings,
            new EmptyChallengeRepository(),
            new EmptyMachineCredentialRepository(),
            new EmptyInstanceSnapshotRepository(),
            operations,
            clock,
            new ManagedInstanceLifecycleSafetyEvaluator(
                operations,
                new EmptyIncidentRepository()));
        var command = new RedeployManagedEventInstanceCommand(InstanceId, "redeploy-key-1");

        var available = await query.Handle(
            new GetManagedEventInstanceQuery(InstanceId),
            CancellationToken.None);
        var first = await handler.Handle(command, CancellationToken.None);
        var replay = await handler.Handle(command, CancellationToken.None);
        var queued = await query.Handle(
            new GetManagedEventInstanceQuery(InstanceId),
            CancellationToken.None);
        var blockedRestart = await handler.Handle(
            new RestartManagedEventInstanceCommand(InstanceId, "restart-key-1"),
            CancellationToken.None);
        var blockedRestartReplay = await handler.Handle(
            new RestartManagedEventInstanceCommand(InstanceId, "restart-key-1"),
            CancellationToken.None);

        await Assert.That(available.Value!.CanRedeploy).IsTrue();
        await Assert.That(available.Value.CanRestart).IsTrue();
        await Assert.That(first.IsSuccess).IsTrue();
        await Assert.That(replay.IsSuccess).IsTrue();
        await Assert.That(first.Value!.Id).IsEqualTo(replay.Value!.Id);
        await Assert.That(first.Value.ManagedEventInstanceId).IsEqualTo(InstanceId);
        await Assert.That(first.Value.DeploymentId).IsNull();
        await Assert.That(operations.Values).HasSingleItem();
        await Assert.That(audits.Entries).HasSingleItem();
        await Assert.That(queued.Value!.CanRedeploy).IsFalse();
        await Assert.That(queued.Value.CanRestart).IsFalse();
        await Assert.That(blockedRestart.IsSuccess).IsFalse();
        await Assert.That(blockedRestart.Error!.Code)
            .IsEqualTo("managed_instance_operation_in_progress");
        await Assert.That(blockedRestartReplay.Error!.Code)
            .IsEqualTo("managed_instance_operation_in_progress");
    }

    [Test]
    public async Task RedeployWorker_AfterRestartDoesNotRepeatAnAmbiguousProviderAttempt()
    {
        var operation = ProvisioningOperation.CreateManagedInstanceRedeploy(
            Guid.Parse("01980b25-6400-7000-8000-000000000023"),
            InstanceId,
            Guid.Parse("01980b25-6400-7000-8000-000000000024"),
            "correlation-1",
            Now);
        operation.AcquireLease("crashed-worker", Now, TimeSpan.FromMinutes(1));
        operation.StartAttempt(
            Guid.Parse("01980b25-6400-7000-8000-000000000025"),
            ProvisioningOperationSteps.RedeployEventStack,
            "crashed-worker",
            Now);
        var coolify = new DiscoveryOnlyCoolifyClient();
        var audits = new RecordingAuditWriter();
        var processor = new ProvisioningOperationProcessor(
            new ReclaimingLeaseManager(operation),
            new RecordingProvisioningOperationRepository(),
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            coolify,
            null!,
            new DeploymentSpecificationCanonicalizer(),
            new ImmediateUnitOfWork(),
            audits,
            new SequenceUuidGenerator(
                Guid.Parse("01980b25-6400-7000-8000-000000000026")),
            new FixedClock(Now.AddMinutes(2)));

        var processed = await processor.TryProcessNextAsync(
            "replacement-worker",
            new ProvisioningExecutionSettings(
                TimeSpan.FromMinutes(1),
                TimeSpan.FromSeconds(1),
                TimeSpan.FromSeconds(10)),
            CancellationToken.None);

        await Assert.That(processed).IsTrue();
        await Assert.That(operation.Status).IsEqualTo(ProvisioningOperationStatus.Failed);
        await Assert.That(operation.TerminalErrorCode).IsEqualTo("provider_effect_ambiguous");
        await Assert.That(operation.Attempts.Single().Status)
            .IsEqualTo(OperationAttemptStatus.Abandoned);
        await Assert.That(coolify.MutationCalls).IsEqualTo(0);
        await Assert.That(audits.Entries).HasSingleItem();
    }

    [Test]
    public async Task RestartWorker_DispatchesOneRestartAndCompletesTheOperation()
    {
        var instance = ManagedEventInstance.CreateAdopted(
            InstanceId,
            CustomerId,
            "ISLAMU Event Production",
            EventDeploymentMode.SingleTenant,
            ManagedEventEnvironment.Production,
            new Uri("https://events.islamu.example"),
            Now);
        instance.Register(
            new Uri("https://events.islamu.example/api/management"),
            Guid.Parse("01980b25-6400-7000-8000-000000000027"),
            "1.0.0",
            "1.0",
            Guid.Parse("01980b25-6400-7000-8000-000000000028"),
            new string('b', 64),
            Now.AddMinutes(1));
        var connection = InfrastructureConnection.CreateCoolify(
            ConnectionId,
            PartnerId,
            new Uri("https://coolify.example"),
            "team-1",
            "credential-reference",
            [CoolifyTokenPermission.Read, CoolifyTokenPermission.Deploy],
            Now);
        connection.RecordSuccessfulValidation(
            "4.1.2",
            CoolifyCapabilityNames.SnapshotVersion,
            [CoolifyCapabilityNames.TeamRead, CoolifyCapabilityNames.ServicesRestart],
            Now.AddMinutes(1));
        var bindings = new StubBindingRepository();
        await bindings.AddAsync(
            ManagedInstanceProviderResourceBinding.Create(
                Guid.Parse("01980b25-6400-7000-8000-000000000029"),
                InstanceId,
                ConnectionId,
                ManagedInstanceProviderResourceKind.Service,
                ManagedInstanceProviderResourceRole.Runtime,
                "service-uuid",
                ProviderResourceOwnership.PreExisting,
                null,
                Now.AddMinutes(1)),
            CancellationToken.None);
        var operation = ProvisioningOperation.CreateManagedInstanceRestart(
            Guid.Parse("01980b25-6400-7000-8000-00000000002a"),
            InstanceId,
            Guid.Parse("01980b25-6400-7000-8000-00000000002b"),
            "correlation-2",
            Now.AddMinutes(1));
        var coolify = new DiscoveryOnlyCoolifyClient(allowRestart: true);
        var audits = new RecordingAuditWriter();
        var clock = new MutableClock(Now.AddMinutes(2));
        var credentials = new RecordingMachineCredentialRepository();
        await credentials.AddAsync(
            MachineCredentialMetadata.Create(
                Guid.Parse("01980b25-6400-7000-8000-00000000002e"),
                instance.Id,
                MachineCredentialDirection.ControlPlaneToEvent,
                "event-key",
                "machine:test",
                "fingerprint",
                [EventManagementContract.ControlPlaneReadScope],
                clock.UtcNow.AddMinutes(-1),
                clock.UtcNow.AddDays(1)),
            CancellationToken.None);
        var snapshots = new RecordingInstanceSnapshotRepository();
        var eventClient = DispatchProxy.Create<IEventManagementClient, HealthyEventManagementProxy>();
        var eventProxy = (HealthyEventManagementProxy)(object)eventClient;
        eventProxy.Instance = instance;
        eventProxy.Clock = clock;
        var processor = new ProvisioningOperationProcessor(
            new SuccessfulLeaseManager(operation),
            new RecordingProvisioningOperationRepository(),
            null!,
            null!,
            null!,
            new StubManagedInstanceRepository(instance),
            bindings,
            new StubInfrastructureRepository(connection),
            coolify,
            null!,
            new DeploymentSpecificationCanonicalizer(),
            new ImmediateUnitOfWork(),
            audits,
            new SequenceUuidGenerator(
                Guid.Parse("01980b25-6400-7000-8000-00000000002c"),
                Guid.Parse("01980b25-6400-7000-8000-00000000002d"),
                Guid.Parse("01980b25-6400-7000-8000-00000000002f"),
                Guid.Parse("01980b25-6400-7000-8000-000000000030"),
                Guid.Parse("01980b25-6400-7000-8000-000000000031")),
            clock,
            machineCredentials: credentials,
            instanceSnapshots: snapshots,
            eventManagementClient: eventClient);

        var settings = new ProvisioningExecutionSettings(
            TimeSpan.FromMinutes(1),
            TimeSpan.FromSeconds(1),
            TimeSpan.FromSeconds(10));

        var processed = await processor.TryProcessNextAsync(
            "restart-worker",
            settings,
            CancellationToken.None);
        await Assert.That(operation.Status).IsEqualTo(ProvisioningOperationStatus.Pending);
        await Assert.That(operation.CurrentStep)
            .IsEqualTo(ProvisioningOperationSteps.ReconcileObservedState);
        clock.Value = operation.NextAttemptAt!.Value.AddSeconds(1);
        var reconciled = await processor.TryProcessNextAsync(
            "restart-worker",
            settings,
            CancellationToken.None);

        await Assert.That(processed).IsTrue();
        await Assert.That(reconciled).IsTrue();
        await Assert.That(operation.Status).IsEqualTo(ProvisioningOperationStatus.Succeeded);
        await Assert.That(operation.CurrentStep).IsEqualTo(ProvisioningOperationSteps.Completed);
        await Assert.That(coolify.RestartCalls).IsEqualTo(1);
        await Assert.That(coolify.MutationCalls).IsEqualTo(1);
        await Assert.That(audits.Entries.Count).IsEqualTo(2);
        await Assert.That(snapshots.Values).HasSingleItem();
    }

    [Test]
    public async Task RegisterAdoptedInstance_ReplaysReceiptWithoutDuplicatingCredentials()
    {
        var partner = PartnerAccount.Create(PartnerId, "ISLAMU", Now);
        var customer = CustomerAccount.Create(CustomerId, PartnerId, "ISLAMU", null, null, Now);
        var instance = ManagedEventInstance.CreateAdopted(
            InstanceId,
            CustomerId,
            "ISLAMU Event Production",
            EventDeploymentMode.SingleTenant,
            ManagedEventEnvironment.Production,
            new Uri("https://events.islamu.example"),
            Now);
        var instances = new StubManagedInstanceRepository(instance);
        var challenges = new RecordingChallengeRepository();
        var credentials = new RecordingMachineCredentialRepository();
        var credentialStore = new RecordingMachineCredentialStore();
        var audits = new RecordingAuditWriter();
        var ids = new SequenceUuidGenerator(
            Guid.Parse("01980b25-6400-7000-8000-000000000010"),
            Guid.Parse("01980b25-6400-7000-8000-000000000011"),
            Guid.Parse("01980b25-6400-7000-8000-000000000012"),
            Guid.Parse("01980b25-6400-7000-8000-000000000013"),
            Guid.Parse("01980b25-6400-7000-8000-000000000014"));
        var clock = new FixedClock(Now.AddMinutes(1));
        var issue = new IssueManagedInstanceRegistrationChallengeCommandHandler(
            Access(partner, customer, instances),
            challenges,
            new ImmediateUnitOfWork(),
            ids,
            clock,
            new HumanActor(),
            new FixedRequestContext(),
            audits);

        var issued = await issue.Handle(
            new IssueManagedInstanceRegistrationChallengeCommand(InstanceId),
            CancellationToken.None);

        await Assert.That(issued.IsSuccess).IsTrue();
        await Assert.That(challenges.Value!.DeploymentId).IsNull();
        var registrationAttemptId = Guid.Parse("01980b25-6400-7000-8000-000000000015");
        var eventInstanceId = Guid.Parse("01980b25-6400-7000-8000-000000000016");
        var expiry = Now.UtcDateTime.AddDays(90);
        var command = RegistrationCommand(
            issued.Value!.RegistrationToken,
            registrationAttemptId,
            eventInstanceId,
            expiry);
        var complete = new CompleteManagedInstanceRegistrationCommandHandler(
            instances,
            challenges,
            credentials,
            credentialStore,
            new ImmediateUnitOfWork(),
            ids,
            clock,
            new FixedRequestContext(),
            audits);

        var first = await complete.Handle(command, CancellationToken.None);
        var replay = await complete.Handle(command, CancellationToken.None);

        await Assert.That(first.IsSuccess).IsTrue();
        await Assert.That(first.Value!.Replay).IsFalse();
        await Assert.That(replay.IsSuccess).IsTrue();
        await Assert.That(replay.Value!.Replay).IsTrue();
        await Assert.That(challenges.Value.Status).IsEqualTo(RegistrationChallengeStatus.Consumed);
        await Assert.That(credentials.Values).Count().IsEqualTo(2);
        await Assert.That(credentialStore.StoredSecrets).Count().IsEqualTo(2);
        await Assert.That(instance.EventInstanceId).IsEqualTo(eventInstanceId);
        await Assert.That(instance.RegistrationState).IsEqualTo(InstanceRegistrationState.Registered);
    }

    private static CompleteManagedInstanceRegistrationCommand RegistrationCommand(
        string registrationToken,
        Guid registrationAttemptId,
        Guid eventInstanceId,
        DateTime expiry)
    {
        var eventToControlPlane = new ManagedInstanceCredentialInput(
            "0123456789abcdef",
            "event-to-control-plane-secret",
            [EventManagementContract.EventToControlPlaneScope],
            expiry);
        var controlPlaneToEvent = new ManagedInstanceCredentialInput(
            "fedcba9876543210",
            "control-plane-to-event-secret",
            [EventManagementContract.ControlPlaneReadScope, EventManagementContract.ControlPlaneWriteScope],
            expiry);
        var requestHash = RequestHash(
            registrationAttemptId,
            eventInstanceId,
            eventToControlPlane,
            controlPlaneToEvent);
        return new(
            InstanceId,
            registrationAttemptId,
            eventInstanceId,
            registrationToken,
            requestHash,
            EventManagementContract.ApiVersion,
            "1.2.3",
            EventDeploymentMode.SingleTenant,
            eventToControlPlane,
            controlPlaneToEvent);
    }

    private static string RequestHash(
        Guid registrationAttemptId,
        Guid eventInstanceId,
        ManagedInstanceCredentialInput eventToControlPlane,
        ManagedInstanceCredentialInput controlPlaneToEvent)
    {
        var canonical = string.Join('\n',
            registrationAttemptId.ToString("D"),
            InstanceId.ToString("D"),
            eventInstanceId.ToString("D"),
            EventManagementContract.ApiVersion,
            "1.2.3",
            EventDeploymentMode.SingleTenant.ToString(),
            eventToControlPlane.KeyId,
            Fingerprint(eventToControlPlane.Secret),
            controlPlaneToEvent.KeyId,
            Fingerprint(controlPlaneToEvent.Secret),
            eventToControlPlane.ExpiresAt.ToString("O"),
            controlPlaneToEvent.ExpiresAt.ToString("O"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }

    private static string Fingerprint(string secret) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    private static ActivePartnerManagedInstanceAccess Access(
        PartnerAccount partner,
        CustomerAccount customer,
        StubManagedInstanceRepository instances,
        InfrastructureConnection? connection = null) =>
        new(
            new StubPartnerRepository(partner),
            new StubCustomerRepository(customer),
            instances,
            new StubInfrastructureRepository(connection));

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

    private sealed class StubInfrastructureRepository(InfrastructureConnection? connection)
        : IInfrastructureConnectionRepository
    {
        public Task<InfrastructureConnection?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken) =>
            Task.FromResult(connection?.Id == id ? connection : null);

        public Task<PaginatedResult<InfrastructureConnection>> ListAsync(
            IQuerySpecification<InfrastructureConnection> specification,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(InfrastructureConnection value, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class StubManagedInstanceRepository(ManagedEventInstance? value = null)
        : IManagedEventInstanceRepository
    {
        private ManagedEventInstance? _value = value;

        public Task<int> CountByCustomerAsync(
            Guid customerAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(_value?.CustomerAccountId == customerAccountId ? 1 : 0);

        public Task<int> CountActiveByCustomerAsync(
            Guid customerAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(_value?.CustomerAccountId == customerAccountId
                && _value.RegistrationState != InstanceRegistrationState.Revoked
                    ? 1
                    : 0);

        public ManagedEventInstance? Find(Guid id) => _value?.Id == id ? _value : null;

        public Task<ManagedEventInstance?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(_value?.Id == id ? _value : null);

        public Task<ManagedEventInstance?> GetByDeploymentIdAsync(
            Guid deploymentId,
            CancellationToken cancellationToken) =>
            Task.FromResult(_value?.DeploymentId == deploymentId ? _value : null);

        public Task<ManagedEventInstance?> GetByPublicEndpointAsync(
            Uri publicEndpoint,
            CancellationToken cancellationToken) =>
            Task.FromResult(_value?.PublicEndpoint == publicEndpoint ? _value : null);

        public Task<PaginatedResult<ManagedEventInstance>> ListAsync(
            IQuerySpecification<ManagedEventInstance> specification,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(ManagedEventInstance instance, CancellationToken cancellationToken)
        {
            _value = instance;
            return Task.CompletedTask;
        }
    }

    private sealed class StubBindingRepository
        : IManagedInstanceProviderResourceBindingRepository
    {
        public List<ManagedInstanceProviderResourceBinding> Values { get; } = [];

        public Task<IReadOnlyList<ManagedInstanceProviderResourceBinding>> ListByInstanceAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ManagedInstanceProviderResourceBinding>>(
                Values.Where(value => value.ManagedEventInstanceId == managedEventInstanceId).ToArray());

        public Task AddAsync(
            ManagedInstanceProviderResourceBinding binding,
            CancellationToken cancellationToken)
        {
            Values.Add(binding);
            return Task.CompletedTask;
        }
    }

    private sealed class EmptyChallengeRepository : IRegistrationChallengeRepository
    {
        public Task<RegistrationChallenge?> GetActiveByInstanceIdAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken) =>
            Task.FromResult<RegistrationChallenge?>(null);

        public Task AddAsync(RegistrationChallenge challenge, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class EmptyIncidentRepository : IIncidentRepository
    {
        public Task<Incident?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<Incident?>(null);

        public Task<PaginatedResult<Incident>> ListAsync(
            IQuerySpecification<Incident> specification,
            CancellationToken cancellationToken) =>
            Task.FromResult(new PaginatedResult<Incident>([], 1, 10, 0));

        public Task AddAsync(Incident incident, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<bool> HasAnyUnresolvedAsync(
            Guid partnerAccountId,
            Guid managedEventInstanceId,
            IReadOnlyCollection<string> codes,
            CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<IReadOnlyDictionary<Guid, int>> CountUnresolvedByManagedInstancesAsync(
            Guid partnerAccountId,
            IReadOnlyCollection<Guid> managedEventInstanceIds,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, int>>(new Dictionary<Guid, int>());
    }

    private sealed class RecordingChallengeRepository : IRegistrationChallengeRepository
    {
        public RegistrationChallenge? Value { get; private set; }

        public Task<RegistrationChallenge?> GetActiveByInstanceIdAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken) =>
            Task.FromResult(
                Value is { Status: RegistrationChallengeStatus.Active }
                    && Value.ManagedEventInstanceId == managedEventInstanceId
                        ? Value
                        : null);

        public Task AddAsync(RegistrationChallenge challenge, CancellationToken cancellationToken)
        {
            Value = challenge;
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingMachineCredentialRepository : IMachineCredentialMetadataRepository
    {
        public List<MachineCredentialMetadata> Values { get; } = [];

        public Task<MachineCredentialMetadata?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken) =>
            Task.FromResult(Values.SingleOrDefault(value => value.Id == id));

        public Task<MachineCredentialMetadata?> GetActiveByDirectionAsync(
            Guid managedEventInstanceId,
            MachineCredentialDirection direction,
            DateTimeOffset activeAt,
            CancellationToken cancellationToken) =>
            Task.FromResult(Values.SingleOrDefault(value =>
                value.ManagedEventInstanceId == managedEventInstanceId
                && value.Direction == direction
                && value.IsActiveAt(activeAt)));

        public Task<IReadOnlyList<MachineCredentialMetadata>> ListByInstanceIdAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MachineCredentialMetadata>>(
                Values.Where(value => value.ManagedEventInstanceId == managedEventInstanceId).ToArray());

        public Task AddAsync(
            MachineCredentialMetadata credential,
            CancellationToken cancellationToken)
        {
            Values.Add(credential);
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingMachineCredentialStore : IMachineCredentialStore
    {
        public List<string> StoredSecrets { get; } = [];

        public Task<MachineCredentialReference> StoreAsync(
            ReadOnlyMemory<char> credential,
            CancellationToken cancellationToken)
        {
            StoredSecrets.Add(new string(credential.Span));
            return Task.FromResult(new MachineCredentialReference(
                $"machine:{Guid.CreateVersion7():N}"));
        }

        public Task<TResult> UseAsync<TResult>(
            MachineCredentialReference reference,
            UseCredentialAsync<TResult> useCredential,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<MachineCredentialReference> RotateAsync(
            MachineCredentialReference reference,
            ReadOnlyMemory<char> replacement,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task RevokeAsync(
            MachineCredentialReference reference,
            CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class EmptyMachineCredentialRepository : IMachineCredentialMetadataRepository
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
            Task.FromResult<MachineCredentialMetadata?>(null);

        public Task<IReadOnlyList<MachineCredentialMetadata>> ListByInstanceIdAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MachineCredentialMetadata>>([]);

        public Task AddAsync(
            MachineCredentialMetadata credential,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class EmptyInstanceSnapshotRepository : IInstanceSnapshotRepository
    {
        public Task<InstanceSnapshot?> GetLatestAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken) =>
            Task.FromResult<InstanceSnapshot?>(null);

        public Task AddAsync(InstanceSnapshot snapshot, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class RecordingInstanceSnapshotRepository : IInstanceSnapshotRepository
    {
        public List<InstanceSnapshot> Values { get; } = [];

        public Task<InstanceSnapshot?> GetLatestAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Values
                .Where(value => value.ManagedEventInstanceId == managedEventInstanceId)
                .OrderByDescending(value => value.ReceivedAt)
                .FirstOrDefault());

        public Task AddAsync(InstanceSnapshot snapshot, CancellationToken cancellationToken)
        {
            Values.Add(snapshot);
            return Task.CompletedTask;
        }
    }

    private class HealthyEventManagementProxy : DispatchProxy
    {
        public ManagedEventInstance Instance { get; set; } = null!;
        public MutableClock Clock { get; set; } = null!;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.Name == nameof(IEventManagementClient.GetStatusAsync)
                ? Task.FromResult(CommandResult<EventInstanceStatus>.Succeeded(new(
                    Instance.EventInstanceId!.Value,
                    Instance.EventDeploymentMode,
                    Instance.EventVersion!,
                    Instance.ManagementApiVersion!,
                    "Registered",
                    InstanceHealthState.Healthy,
                    Clock.UtcNow)))
                : throw new InvalidOperationException(
                    $"Unexpected Event management call {targetMethod?.Name}.");
    }

    private sealed class RecordingProvisioningOperationRepository(
        StubManagedInstanceRepository? instances = null) : IProvisioningOperationRepository
    {
        public List<ProvisioningOperation> Values { get; } = [];

        public Task<int> CountActiveAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Values.Count(IsActive));

        public Task<int> CountActiveByDeploymentAsync(
            Guid deploymentId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Values.Count(operation =>
                IsActive(operation) && DeploymentId(operation) == deploymentId));

        public Task<int> GetMaximumActiveByDeploymentAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Values
                .Where(IsActive)
                .Select(DeploymentId)
                .Where(deploymentId => deploymentId.HasValue)
                .GroupBy(deploymentId => deploymentId)
                .Select(group => group.Count())
                .DefaultIfEmpty(0)
                .Max());

        public Task<PaginatedResult<ProvisioningOperation>> ListByCustomerAsync(
            Guid customerAccountId,
            PageRequest page,
            CancellationToken cancellationToken)
        {
            var matches = Values
                .Where(operation => operation.ManagedEventInstanceId is { } instanceId
                    && instances?.Find(instanceId)?.CustomerAccountId == customerAccountId)
                .OrderByDescending(operation => operation.UpdatedAt)
                .ThenBy(operation => operation.Id)
                .ToArray();
            return Task.FromResult(new PaginatedResult<ProvisioningOperation>(
                matches.Skip(page.Offset).Take(page.PageSize).ToArray(),
                page.PageNumber,
                page.PageSize,
                matches.LongLength));
        }

        public Task<ProvisioningOperation?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken) =>
            Task.FromResult(Values.SingleOrDefault(value => value.Id == id));

        public Task<ProvisioningOperation?> GetByIdempotencyRecordIdAsync(
            Guid idempotencyRecordId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Values.SingleOrDefault(value =>
                value.IdempotencyRecordId == idempotencyRecordId));

        public Task<ProvisioningOperation?> GetByDeploymentRevisionAsync(
            Guid deploymentId,
            long approvedRevision,
            CancellationToken cancellationToken) =>
            Task.FromResult<ProvisioningOperation?>(null);

        public Task<ProvisioningOperation?> GetActiveByManagedInstanceAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Values.SingleOrDefault(value =>
                value.ManagedEventInstanceId == managedEventInstanceId
                && value.Status is ProvisioningOperationStatus.Pending
                    or ProvisioningOperationStatus.Running));

        public Task<ProvisioningOperation?> GetLatestManagedInstanceLifecycleAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Values
                .Where(value => value.ManagedEventInstanceId == managedEventInstanceId
                    && value.Kind is ProvisioningOperationKind.Restart or ProvisioningOperationKind.Redeploy)
                .OrderByDescending(value => value.CreatedAt)
                .FirstOrDefault());

        public Task<PaginatedResult<ProvisioningOperation>> ListAsync(
            IQuerySpecification<ProvisioningOperation> specification,
            CancellationToken cancellationToken)
        {
            var page = specification.Page ?? new PageRequest();
            var matches = (specification.Criteria is null
                    ? Values
                    : Values.Where(specification.Criteria.Compile()))
                .OrderByDescending(value => value.UpdatedAt)
                .ThenBy(value => value.Id)
                .ToArray();
            return Task.FromResult(new PaginatedResult<ProvisioningOperation>(
                matches.Skip(page.Offset).Take(page.PageSize).ToArray(),
                page.PageNumber,
                page.PageSize,
                matches.LongLength));
        }

        public Task AddAsync(ProvisioningOperation operation, CancellationToken cancellationToken)
        {
            Values.Add(operation);
            return Task.CompletedTask;
        }

        private Guid? DeploymentId(ProvisioningOperation operation) =>
            operation.DeploymentId
            ?? (operation.ManagedEventInstanceId is { } instanceId
                ? instances?.Find(instanceId)?.DeploymentId
                : null);

        private static bool IsActive(ProvisioningOperation operation) =>
            operation.Status is ProvisioningOperationStatus.Pending
                or ProvisioningOperationStatus.Running;
    }

    private sealed class InMemoryIdempotencyRepository : IIdempotencyRepository
    {
        private readonly Dictionary<(string Route, string ActorId, string Key), IdempotencyRecord> _values = [];

        public Task<IdempotencyRecord?> GetAsync(
            string route,
            string actorId,
            string key,
            CancellationToken cancellationToken)
        {
            _values.TryGetValue((route, actorId, key), out var record);
            return Task.FromResult(record);
        }

        public Task<bool> TryAddAsync(IdempotencyRecord record, CancellationToken cancellationToken) =>
            Task.FromResult(_values.TryAdd((record.Route, record.ActorId, record.Key), record));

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
            var record = _values.Values.SingleOrDefault(value => value.Id == id);
            if (record is null)
            {
                return Task.FromResult(false);
            }

            apply(record);
            return Task.FromResult(true);
        }
    }

    private sealed class DiscoveryOnlyCoolifyClient(bool allowRestart = false) : ICoolifyClient
    {
        public int MutationCalls { get; private set; }
        public int RestartCalls { get; private set; }

        public Task<CommandResult<IReadOnlyList<CoolifyProjectSummary>>> ListProjectsAsync(
            Uri endpoint,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) =>
            Succeeded<IReadOnlyList<CoolifyProjectSummary>>([new(10, "project-uuid", "Project")]);

        public Task<CommandResult<IReadOnlyList<CoolifyEnvironmentSummary>>> ListEnvironmentsAsync(
            Uri endpoint,
            string projectUuid,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) =>
            Succeeded<IReadOnlyList<CoolifyEnvironmentSummary>>(
                [new(20, "environment-uuid", "project-uuid", "production")]);

        public Task<CommandResult<IReadOnlyList<CoolifyServiceSummary>>> ListServicesAsync(
            Uri endpoint,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) =>
            Succeeded<IReadOnlyList<CoolifyServiceSummary>>(
                [new(30, "service-uuid", "Event", 20, 1, "docker-compose")]);

        public Task<CommandResult<IReadOnlyList<CoolifyServerSummary>>> ListServersAsync(
            Uri endpoint,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) =>
            Succeeded<IReadOnlyList<CoolifyServerSummary>>(
                [new(1, "server-uuid", "Server", true, true)]);

        public Task<CommandResult<CoolifyConnectionCapabilities>> ValidateConnectionAsync(
            Uri endpoint,
            string teamReference,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommandResult<IReadOnlyList<CoolifyRunningDeploymentSummary>>>
            ListRunningDeploymentsAsync(
                Uri endpoint,
                ConnectorCredentialReference credentialReference,
                CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommandResult<CoolifyResourceReference>> CreateProjectAsync(
            Uri endpoint,
            string name,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) => Mutation<CoolifyResourceReference>();

        public Task<CommandResult<CoolifyResourceReference>> CreateEnvironmentAsync(
            Uri endpoint,
            string projectUuid,
            string name,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) => Mutation<CoolifyResourceReference>();

        public Task<CommandResult<CoolifyResourceReference>> CreateServiceAsync(
            Uri endpoint,
            CoolifyServiceDefinition definition,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) => Mutation<CoolifyResourceReference>();

        public Task<CommandResult<CoolifyResourceReference>> UpdateServiceAsync(
            Uri endpoint,
            string serviceUuid,
            CoolifyServiceDefinition definition,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) => Mutation<CoolifyResourceReference>();

        public Task<CommandResult<bool>> UpdateServiceEnvironmentAsync(
            Uri endpoint,
            string serviceUuid,
            IReadOnlyList<CoolifyServiceEnvironmentVariable> variables,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) => Mutation<bool>();

        public Task<CommandResult<bool>> StartServiceAsync(
            Uri endpoint,
            string serviceUuid,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) => Mutation<bool>();

        public Task<CommandResult<bool>> RedeployServiceAsync(
            Uri endpoint,
            string serviceUuid,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) => Mutation<bool>();

        public Task<CommandResult<bool>> RestartServiceAsync(
            Uri endpoint,
            string serviceUuid,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken)
        {
            MutationCalls++;
            RestartCalls++;
            return allowRestart
                ? Succeeded(true)
                : throw new InvalidOperationException("Provider mutation was not expected.");
        }

        public Task<CommandResult<CoolifyServiceStateObservation>> ObserveServiceStateAsync(
            Uri endpoint,
            string serviceUuid,
            CoolifyServiceDefinition definition,
            IReadOnlyList<CoolifyServiceEnvironmentVariable> variables,
            ConnectorCredentialReference credentialReference,
            CancellationToken cancellationToken) => Mutation<CoolifyServiceStateObservation>();

        private static Task<CommandResult<T>> Succeeded<T>(T value) =>
            Task.FromResult(CommandResult<T>.Succeeded(value));

        private Task<CommandResult<T>> Mutation<T>()
        {
            MutationCalls++;
            throw new InvalidOperationException("Provider mutation was not expected.");
        }
    }

    private sealed class ImmediateUnitOfWork : IUnitOfWork
    {
        public async Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken) =>
            await operation(cancellationToken);

        public async Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken) =>
            await operation(cancellationToken);
    }

    private sealed class ReclaimingLeaseManager(ProvisioningOperation operation)
        : IOperationLeaseManager
    {
        private bool _claimed;

        public Task<ProvisioningOperation?> TryClaimNextAsync(
            string leaseOwner,
            DateTimeOffset claimedAt,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken)
        {
            if (_claimed)
            {
                return Task.FromResult<ProvisioningOperation?>(null);
            }

            _claimed = true;
            operation.AcquireLease(leaseOwner, claimedAt, leaseDuration);
            return Task.FromResult<ProvisioningOperation?>(operation);
        }

        public Task<bool> HeartbeatAsync(
            Guid operationId,
            string leaseOwner,
            DateTimeOffset heartbeatAt,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken) =>
            throw new InvalidOperationException("An ambiguous redeploy must fail before a heartbeat.");

        public Task<bool> ReleaseAsync(
            Guid operationId,
            string leaseOwner,
            DateTimeOffset releasedAt,
            CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The terminal ambiguous operation must not release a lease.");
    }

    private sealed class SuccessfulLeaseManager(ProvisioningOperation operation)
        : IOperationLeaseManager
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
            CancellationToken cancellationToken)
        {
            operation.RenewLease(leaseOwner, heartbeatAt, leaseDuration);
            return Task.FromResult(true);
        }

        public Task<bool> ReleaseAsync(
            Guid operationId,
            string leaseOwner,
            DateTimeOffset releasedAt,
            CancellationToken cancellationToken)
        {
            operation.ReleaseLease(leaseOwner, releasedAt);
            return Task.FromResult(true);
        }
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

    private sealed class MutableClock(DateTimeOffset value) : IClock
    {
        public DateTimeOffset Value { get; set; } = value;
        public DateTimeOffset UtcNow => Value;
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
        public string CorrelationId => "01980b25-6400-7000-8000-00000000000c";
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
