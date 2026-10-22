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
using Event.ControlPlane.Domain.Security;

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
    public async Task AdoptExistingSingleTenant_RetryConstructsFreshEntityWithStableIdentity()
    {
        var partner = PartnerAccount.Create(PartnerId, "ISLAMU", Now);
        var customer = CustomerAccount.Create(CustomerId, PartnerId, "ISLAMU", null, null, Now);
        var instances = new StubManagedInstanceRepository();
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
            new RetryingUnitOfWork(instances.Reset),
            new SequenceUuidGenerator(
                InstanceId,
                Guid.Parse("01980b25-6400-7000-8000-000000000005"),
                Guid.Parse("01980b25-6400-7000-8000-000000000006")),
            new FixedClock(Now.AddMinutes(1)),
            new HumanActor(),
            new FixedRequestContext(),
            new RecordingAuditWriter(),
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
        await Assert.That(instances.Added).Count().IsEqualTo(2);
        await Assert.That(ReferenceEquals(instances.Added[0], instances.Added[1])).IsFalse();
        await Assert.That(instances.Added.Select(value => value.Id).Distinct()).HasSingleItem();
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
    [Arguments(false)]
    [Arguments(true)]
    [Category("EventCompatibilityRefusal")]
    public async Task LifecycleScheduling_ReplaysRestartButRefusesUnprovenRedeploy(bool redeploy)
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
        var available = await query.Handle(
            new GetManagedEventInstanceQuery(InstanceId),
            CancellationToken.None);
        var first = await ScheduleAsync();
        var replay = await ScheduleAsync();

        await Assert.That(available.Value!.CanRedeploy).IsFalse();
        await Assert.That(available.Value.CanRestart).IsTrue();
        if (redeploy)
        {
            await Assert.That(first.IsSuccess).IsFalse();
            await Assert.That(first.Error!.Code).IsEqualTo("event_compatibility_unproven");
            await Assert.That(replay.Error!.Code).IsEqualTo(first.Error.Code);
            await Assert.That(operations.Values).IsEmpty();
            await Assert.That(audits.Entries).IsEmpty();
            return;
        }

        var queued = await query.Handle(
            new GetManagedEventInstanceQuery(InstanceId),
            CancellationToken.None);
        var blockedRestart = await handler.Handle(
            new RedeployManagedEventInstanceCommand(InstanceId, "redeploy-key-2"),
            CancellationToken.None);
        var blockedRestartReplay = await handler.Handle(
            new RedeployManagedEventInstanceCommand(InstanceId, "redeploy-key-2"),
            CancellationToken.None);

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
            .IsEqualTo("event_compatibility_unproven");
        await Assert.That(blockedRestartReplay.Error!.Code)
            .IsEqualTo("event_compatibility_unproven");

        Task<CommandResult<ProvisioningOperationView>> ScheduleAsync() => redeploy
            ? handler.Handle(new RedeployManagedEventInstanceCommand(InstanceId, "lifecycle-key-1"), CancellationToken.None)
            : handler.Handle(new RestartManagedEventInstanceCommand(InstanceId, "lifecycle-key-1"), CancellationToken.None);
    }

    [Test]
    [Category("EventCompatibilityRefusal")]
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
        var operations = new RecordingProvisioningOperationRepository();
        operations.Values.Add(operation);
        var processor = new ProvisioningOperationProcessor(
            new ReclaimingLeaseManager(operation),
            operations,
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
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    [Category("EventCompatibilityRefusal")]
    public async Task LifecycleWorker_RefusesQueuedRedeployButPreservesRestartAndReadOnlyReconciliation(
        bool redeploy, bool reconciliationOnly)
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
            [CoolifyCapabilityNames.TeamRead, CoolifyCapabilityNames.ServicesRestart,
                CoolifyCapabilityNames.ServicesRedeploy],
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
        var operation = redeploy
            ? ProvisioningOperation.CreateManagedInstanceRedeploy(
                Guid.CreateVersion7(), InstanceId, Guid.CreateVersion7(), "correlation-2", Now.AddMinutes(1))
            : ProvisioningOperation.CreateManagedInstanceRestart(
            Guid.Parse("01980b25-6400-7000-8000-00000000002a"),
            InstanceId,
            Guid.Parse("01980b25-6400-7000-8000-00000000002b"),
            "correlation-2",
            Now.AddMinutes(1));
        var coolify = new DiscoveryOnlyCoolifyClient(allowRestart: true);
        var audits = new RecordingAuditWriter();
        var clock = new MutableClock(Now.AddMinutes(2));
        if (reconciliationOnly)
        {
            operation.AcquireLease("previous-worker", Now.AddMinutes(1), TimeSpan.FromMinutes(1));
            var attemptId = Guid.CreateVersion7();
            operation.StartAttempt(attemptId, operation.CurrentStep, "previous-worker", Now.AddMinutes(1));
            operation.CompleteAttempt(attemptId, "previous-worker", true, null, null, null, Now.AddMinutes(1));
            operation.AdvanceStep("previous-worker", operation.CurrentStep,
                ProvisioningOperationSteps.ReconcileObservedState, Now.AddMinutes(1));
            operation.ReleaseLease("previous-worker", Now.AddMinutes(1));
        }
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
        var operations = new RecordingProvisioningOperationRepository();
        operations.Values.Add(operation);
        var processor = new ProvisioningOperationProcessor(
            new SuccessfulLeaseManager(operation),
            operations,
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
        await Assert.That(processed).IsTrue();
        if (redeploy && !reconciliationOnly)
        {
            await Assert.That(operation.Status).IsEqualTo(ProvisioningOperationStatus.Failed);
            await Assert.That(operation.TerminalErrorCode).IsEqualTo("event_compatibility_unproven");
            await Assert.That(operation.Attempts).IsEmpty();
            await Assert.That(coolify.MutationCalls).IsEqualTo(0);
            await Assert.That(snapshots.Values).IsEmpty();
            return;
        }

        if (!reconciliationOnly)
        {
            await Assert.That(operation.Status).IsEqualTo(ProvisioningOperationStatus.Pending);
            await Assert.That(operation.CurrentStep)
                .IsEqualTo(ProvisioningOperationSteps.ReconcileObservedState);
            clock.Value = operation.NextAttemptAt!.Value.AddSeconds(1);
            var reconciled = await processor.TryProcessNextAsync(
                "restart-worker",
                settings,
                CancellationToken.None);
            await Assert.That(reconciled).IsTrue();
        }
        await Assert.That(operation.Status).IsEqualTo(ProvisioningOperationStatus.Succeeded);
        await Assert.That(operation.CurrentStep).IsEqualTo(ProvisioningOperationSteps.Completed);
        await Assert.That(coolify.RestartCalls).IsEqualTo(reconciliationOnly ? 0 : 1);
        await Assert.That(coolify.MutationCalls).IsEqualTo(reconciliationOnly ? 0 : 1);
        await Assert.That(audits.Entries.Count).IsEqualTo(reconciliationOnly ? 1 : 2);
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
        var clock = new MutableClock(Now.AddMinutes(1));
        var issue = new IssueManagedInstanceRegistrationChallengeCommandHandler(
            Access(partner, customer, instances),
            instances,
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
        var registrationUnitOfWork = new ImmediateUnitOfWork();
        var registrationIntents = CredentialFileIntentTestSupport.Create(
            registrationUnitOfWork,
            clock);
        var complete = new CompleteManagedInstanceRegistrationCommandHandler(
            instances,
            challenges,
            credentials,
            credentialStore,
            registrationIntents.Coordinator,
            registrationUnitOfWork,
            ids,
            clock,
            new FixedRequestContext(),
            audits);

        var first = await complete.Handle(command, CancellationToken.None);
        clock.Value = challenges.Value!.ExpiresAt.AddSeconds(1);
        var replay = await complete.Handle(command, CancellationToken.None);
        var alteredTokenResult = await complete.Handle(
            command with { RegistrationToken = "altered-registration-token" },
            CancellationToken.None);
        var altered = await complete.Handle(
            command with { EventVersion = "9.9.9" },
            CancellationToken.None);
        var selfConsistentAltered = command with
        {
            EventVersion = "9.9.9",
            RequestHash = RequestHash(
                registrationAttemptId,
                eventInstanceId,
                command.EventToControlPlaneCredential,
                command.ControlPlaneToEventCredential,
                "9.9.9")
        };
        var selfConsistentAlteredResult = await complete.Handle(
            selfConsistentAltered,
            CancellationToken.None);
        var differentAttemptResult = await complete.Handle(
            RegistrationCommand(
                issued.Value.RegistrationToken,
                Guid.Parse("01980b25-6400-7000-8000-000000000017"),
                eventInstanceId,
                expiry),
            CancellationToken.None);

        await Assert.That(first.IsSuccess).IsTrue();
        await Assert.That(first.Value!.Replay).IsFalse();
        await Assert.That(replay.IsSuccess).IsTrue();
        await Assert.That(replay.Value!.Replay).IsTrue();
        await Assert.That(alteredTokenResult.IsSuccess).IsFalse();
        await Assert.That(alteredTokenResult.Error!.Code)
            .IsEqualTo("registration_challenge_invalid");
        await Assert.That(alteredTokenResult.Error.Category)
            .IsEqualTo(ApplicationErrorCategory.Authentication);
        await Assert.That(altered.IsSuccess).IsFalse();
        await Assert.That(altered.Error!.Code).IsEqualTo("registration_challenge_invalid");
        await Assert.That(altered.Error.Category).IsEqualTo(ApplicationErrorCategory.Authentication);
        await Assert.That(selfConsistentAlteredResult.IsSuccess).IsFalse();
        await Assert.That(selfConsistentAlteredResult.Error!.Code)
            .IsEqualTo("registration_challenge_invalid");
        await Assert.That(selfConsistentAlteredResult.Error.Category)
            .IsEqualTo(ApplicationErrorCategory.Authentication);
        await Assert.That(differentAttemptResult.IsSuccess).IsFalse();
        await Assert.That(differentAttemptResult.Error!.Code)
            .IsEqualTo("registration_challenge_invalid");
        await Assert.That(differentAttemptResult.Error.Category)
            .IsEqualTo(ApplicationErrorCategory.Authentication);
        await Assert.That(challenges.Value.Status).IsEqualTo(RegistrationChallengeStatus.Consumed);
        await Assert.That(challenges.Value.AttemptCount).IsEqualTo(1);
        await Assert.That(challenges.ReloadCount).IsEqualTo(1);
        await Assert.That(credentials.Values).Count().IsEqualTo(2);
        await Assert.That(credentialStore.StoredSecrets).Count().IsEqualTo(2);
        await Assert.That(instance.EventInstanceId).IsEqualTo(eventInstanceId);
        await Assert.That(instance.RegistrationState).IsEqualTo(InstanceRegistrationState.Registered);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RegistrationConcurrencyFailure_ReconcilesCommittedReceiptAndRevokesCandidates(
        bool alterAttempt)
    {
        const string registrationToken = "concurrent-registration-token";
        var initialInstance = AdoptedInstance();
        var committedInstance = AdoptedInstance();
        var initialChallenge = RegistrationChallengeFor(registrationToken);
        var committedChallenge = RegistrationChallengeFor(registrationToken);
        var instances = new StubManagedInstanceRepository(initialInstance);
        var challenges = new RecordingChallengeRepository();
        await challenges.AddAsync(initialChallenge, CancellationToken.None);
        var winner = RegistrationCommand(
            registrationToken,
            Guid.Parse("01980b25-6400-7000-8000-000000000019"),
            Guid.Parse("01980b25-6400-7000-8000-00000000001a"),
            Now.UtcDateTime.AddDays(90));
        committedInstance.Register(
            new Uri(committedInstance.PublicEndpoint, "/api/management/"),
            winner.EventInstanceId,
            winner.EventVersion,
            winner.ManagementApiVersion,
            winner.RegistrationAttemptId,
            winner.RequestHash,
            Now.AddMinutes(1));
        committedChallenge.TryConsume(
            SHA256.HashData(Encoding.UTF8.GetBytes(registrationToken)),
            Now.AddMinutes(1));
        var submitted = alterAttempt
            ? RegistrationCommand(
                registrationToken,
                Guid.Parse("01980b25-6400-7000-8000-00000000001b"),
                winner.EventInstanceId,
                Now.UtcDateTime.AddDays(90))
            : winner;
        var credentialStore = new RecordingMachineCredentialStore();
        var concurrencyUnitOfWork = new ConcurrencyLosingUnitOfWork(() =>
        {
            instances.Replace(committedInstance);
            challenges.Replace(committedChallenge);
        });
        var concurrencyClock = new FixedClock(Now.AddMinutes(1));
        var concurrencyIntents = CredentialFileIntentTestSupport.Create(
            concurrencyUnitOfWork,
            concurrencyClock);
        var handler = new CompleteManagedInstanceRegistrationCommandHandler(
            instances,
            challenges,
            new RecordingMachineCredentialRepository(),
            credentialStore,
            concurrencyIntents.Coordinator,
            concurrencyUnitOfWork,
            new SequenceUuidGenerator(
                Guid.Parse("01980b25-6400-7000-8000-00000000001c"),
                Guid.Parse("01980b25-6400-7000-8000-00000000001d")),
            concurrencyClock,
            new FixedRequestContext(),
            new RecordingAuditWriter());

        var result = await handler.Handle(submitted, CancellationToken.None);

        await Assert.That(result.IsSuccess).IsEqualTo(!alterAttempt);
        if (alterAttempt)
        {
            await Assert.That(result.Error!.Code).IsEqualTo("registration_challenge_invalid");
            await Assert.That(result.Error.Category).IsEqualTo(ApplicationErrorCategory.Authentication);
        }
        else
        {
            await Assert.That(result.Value!.Replay).IsTrue();
        }

        await Assert.That(credentialStore.StoredReferences).Count().IsEqualTo(2);
        await Assert.That(credentialStore.RevokedReferences).IsEmpty();
        await Assert.That(concurrencyIntents.Repository.Values).Count().IsEqualTo(2);
        await Assert.That(concurrencyIntents.Repository.Values.All(intent =>
            intent.Purpose == Event.ControlPlane.Domain.Security.CredentialFileIntentPurpose.Delete))
            .IsTrue();
    }

    [Test]
    public async Task RegistrationTransactionException_RevokesBothCandidateCredentials()
    {
        const string registrationToken = "transaction-failure-token";
        var instances = new StubManagedInstanceRepository(AdoptedInstance());
        var challenges = new RecordingChallengeRepository();
        await challenges.AddAsync(
            RegistrationChallengeFor(registrationToken),
            CancellationToken.None);
        var credentialStore = new RecordingMachineCredentialStore();
        var transactionFailure = new InvalidOperationException("transaction failed");
        var transactionUnitOfWork = new ThrowingUnitOfWork(transactionFailure);
        var transactionClock = new FixedClock(Now.AddMinutes(1));
        var transactionIntents = CredentialFileIntentTestSupport.Create(
            transactionUnitOfWork,
            transactionClock);
        var handler = new CompleteManagedInstanceRegistrationCommandHandler(
            instances,
            challenges,
            new RecordingMachineCredentialRepository(),
            credentialStore,
            transactionIntents.Coordinator,
            transactionUnitOfWork,
            new SequenceUuidGenerator(
                Guid.Parse("01980b25-6400-7000-8000-00000000001e"),
                Guid.Parse("01980b25-6400-7000-8000-00000000001f")),
            transactionClock,
            new FixedRequestContext(),
            new RecordingAuditWriter());
        var command = RegistrationCommand(
            registrationToken,
            Guid.Parse("01980b25-6400-7000-8000-000000000020"),
            Guid.Parse("01980b25-6400-7000-8000-000000000021"),
            Now.UtcDateTime.AddDays(90));

        Exception? observed = null;
        try
        {
            await handler.Handle(command, CancellationToken.None);
        }
        catch (Exception exception)
        {
            observed = exception;
        }

        await Assert.That(observed).IsSameReferenceAs(transactionFailure);
        await Assert.That(credentialStore.StoredReferences).Count().IsEqualTo(2);
        await Assert.That(credentialStore.RevokedReferences).IsEmpty();
        await Assert.That(transactionIntents.Repository.Values).Count().IsEqualTo(2);
    }

    [Test]
    public async Task RegistrationSecondCredentialWriteFailure_QueuesBothCandidatesForCleanup()
    {
        const string registrationToken = "partial-credential-write-token";
        var instances = new StubManagedInstanceRepository(AdoptedInstance());
        var challenges = new RecordingChallengeRepository();
        await challenges.AddAsync(
            RegistrationChallengeFor(registrationToken),
            CancellationToken.None);
        var credentialStore = new RecordingMachineCredentialStore { FailOnStoreCall = 2 };
        var unitOfWork = new ImmediateUnitOfWork();
        var clock = new FixedClock(Now.AddMinutes(1));
        var intents = CredentialFileIntentTestSupport.Create(unitOfWork, clock);
        var handler = new CompleteManagedInstanceRegistrationCommandHandler(
            instances,
            challenges,
            new RecordingMachineCredentialRepository(),
            credentialStore,
            intents.Coordinator,
            unitOfWork,
            new SequenceUuidGenerator(
                Guid.Parse("01980b25-6400-7000-8000-000000000028"),
                Guid.Parse("01980b25-6400-7000-8000-000000000029")),
            clock,
            new FixedRequestContext(),
            new RecordingAuditWriter());

        var result = await handler.Handle(
            RegistrationCommand(
                registrationToken,
                Guid.Parse("01980b25-6400-7000-8000-000000000022"),
                Guid.Parse("01980b25-6400-7000-8000-000000000023"),
                Now.UtcDateTime.AddDays(90)),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("machine_credential_store_unavailable");
        await Assert.That(credentialStore.StoredReferences).HasSingleItem();
        await Assert.That(credentialStore.RevokedReferences).IsEmpty();
        await Assert.That(intents.Repository.Values).Count().IsEqualTo(2);
        await Assert.That(intents.Repository.Values.All(intent =>
            intent.Purpose == CredentialFileIntentPurpose.Delete)).IsTrue();
    }

    [Test]
    public async Task RegistrationChallengeExpiryDuringCredentialWrites_RejectsAndQueuesBothCandidates()
    {
        const string registrationToken = "challenge-expiry-during-write-token";
        var instances = new StubManagedInstanceRepository(AdoptedInstance());
        var challenges = new RecordingChallengeRepository();
        var challenge = RegistrationChallengeFor(registrationToken);
        await challenges.AddAsync(challenge, CancellationToken.None);
        var clock = new MutableClock(Now.AddMinutes(1));
        var credentialStore = new RecordingMachineCredentialStore
        {
            AfterStoreCall = call =>
            {
                if (call == 2)
                {
                    clock.Value = challenge.ExpiresAt.AddTicks(1);
                }
            }
        };
        var credentials = new RecordingMachineCredentialRepository();
        var unitOfWork = new ImmediateUnitOfWork();
        var intents = CredentialFileIntentTestSupport.Create(unitOfWork, clock);
        var handler = new CompleteManagedInstanceRegistrationCommandHandler(
            instances,
            challenges,
            credentials,
            credentialStore,
            intents.Coordinator,
            unitOfWork,
            new SequenceUuidGenerator(
                Guid.Parse("01980b25-6400-7000-8000-00000000002a"),
                Guid.Parse("01980b25-6400-7000-8000-00000000002b"),
                Guid.Parse("01980b25-6400-7000-8000-00000000002e")),
            clock,
            new FixedRequestContext(),
            new RecordingAuditWriter());

        var result = await handler.Handle(
            RegistrationCommand(
                registrationToken,
                Guid.Parse("01980b25-6400-7000-8000-000000000024"),
                Guid.Parse("01980b25-6400-7000-8000-000000000025"),
                Now.UtcDateTime.AddDays(90)),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("registration_challenge_invalid");
        await Assert.That(credentials.Values).IsEmpty();
        await Assert.That(challenge.Status).IsEqualTo(RegistrationChallengeStatus.Active);
        await Assert.That(challenge.AttemptCount).IsEqualTo(0);
        await Assert.That(intents.Repository.Values).Count().IsEqualTo(2);
        await Assert.That(intents.Repository.Values.All(intent =>
            intent.Purpose == CredentialFileIntentPurpose.Delete)).IsTrue();
    }

    [Test]
    public async Task CredentialExpiryDuringRegistrationWrites_RejectsBeforeBindingCandidates()
    {
        const string registrationToken = "credential-expiry-during-write-token";
        var instances = new StubManagedInstanceRepository(AdoptedInstance());
        var challenges = new RecordingChallengeRepository();
        await challenges.AddAsync(
            RegistrationChallengeFor(registrationToken),
            CancellationToken.None);
        var clock = new MutableClock(Now.AddMinutes(1));
        var credentialStore = new RecordingMachineCredentialStore
        {
            AfterStoreCall = call =>
            {
                if (call == 2)
                {
                    clock.Value = Now.AddMinutes(3);
                }
            }
        };
        var credentials = new RecordingMachineCredentialRepository();
        var unitOfWork = new ImmediateUnitOfWork();
        var intents = CredentialFileIntentTestSupport.Create(unitOfWork, clock);
        var handler = new CompleteManagedInstanceRegistrationCommandHandler(
            instances,
            challenges,
            credentials,
            credentialStore,
            intents.Coordinator,
            unitOfWork,
            new SequenceUuidGenerator(
                Guid.Parse("01980b25-6400-7000-8000-00000000002c"),
                Guid.Parse("01980b25-6400-7000-8000-00000000002d"),
                Guid.Parse("01980b25-6400-7000-8000-00000000002f")),
            clock,
            new FixedRequestContext(),
            new RecordingAuditWriter());

        var result = await handler.Handle(
            RegistrationCommand(
                registrationToken,
                Guid.Parse("01980b25-6400-7000-8000-000000000026"),
                Guid.Parse("01980b25-6400-7000-8000-000000000027"),
                Now.UtcDateTime.AddMinutes(2)),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("machine_credential_expiry_invalid");
        await Assert.That(credentials.Values).IsEmpty();
        await Assert.That(intents.Repository.Values).Count().IsEqualTo(2);
        await Assert.That(intents.Repository.Values.All(intent =>
            intent.Purpose == CredentialFileIntentPurpose.Delete)).IsTrue();
    }

    private static ManagedEventInstance AdoptedInstance() =>
        ManagedEventInstance.CreateAdopted(
            InstanceId,
            CustomerId,
            "ISLAMU Event Production",
            EventDeploymentMode.SingleTenant,
            ManagedEventEnvironment.Production,
            new Uri("https://events.islamu.example"),
            Now);

    private static RegistrationChallenge RegistrationChallengeFor(string token) =>
        RegistrationChallenge.CreateSha256(
            Guid.CreateVersion7(),
            null,
            InstanceId,
            SHA256.HashData(Encoding.UTF8.GetBytes(token)),
            RegistrationChallenge.MaximumAttempts,
            Now,
            Now.Add(RegistrationChallenge.MaximumLifetime));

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
        ManagedInstanceCredentialInput controlPlaneToEvent,
        string eventVersion = "1.2.3")
    {
        var canonical = string.Join('\n',
            registrationAttemptId.ToString("D"),
            InstanceId.ToString("D"),
            eventInstanceId.ToString("D"),
            EventManagementContract.ApiVersion,
            eventVersion,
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
        public List<ManagedEventInstance> Added { get; } = [];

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
            Added.Add(instance);
            _value = instance;
            return Task.CompletedTask;
        }

        public void Reset() => _value = null;
        public void Replace(ManagedEventInstance instance) => _value = instance;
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
        public int ReloadCount { get; private set; }

        public Task<RegistrationChallenge?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken) =>
            Task.FromResult(Value?.Id == id ? Value : null);

        public Task<RegistrationChallenge?> ReloadAsync(
            Guid id,
            CancellationToken cancellationToken)
        {
            ReloadCount++;
            return GetByIdAsync(id, cancellationToken);
        }

        public Task<RegistrationChallenge?> GetActiveByInstanceIdAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken) =>
            Task.FromResult(
                Value is { Status: RegistrationChallengeStatus.Active }
                    && Value.ManagedEventInstanceId == managedEventInstanceId
                        ? Value
                        : null);

        public Task<RegistrationChallenge?> GetAuthenticatableByInstanceIdAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken) =>
            Task.FromResult(
                Value is { Status: RegistrationChallengeStatus.Active or RegistrationChallengeStatus.Consumed }
                    && Value.ManagedEventInstanceId == managedEventInstanceId
                        ? Value
                        : null);

        public Task AddAsync(RegistrationChallenge challenge, CancellationToken cancellationToken)
        {
            Value = challenge;
            return Task.CompletedTask;
        }

        public void Replace(RegistrationChallenge challenge) => Value = challenge;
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
        private readonly object _gate = new();
        private int _storeCalls;
        public List<string> StoredSecrets { get; } = [];
        public List<MachineCredentialReference> StoredReferences { get; } = [];
        public List<MachineCredentialReference> RevokedReferences { get; } = [];
        public int? FailOnStoreCall { get; init; }
        public Action<int>? AfterStoreCall { get; init; }

        public MachineCredentialReference ReserveReference() =>
            new($"machine:{Guid.CreateVersion7():N}");

        public Task StoreAsync(
            MachineCredentialReference reference,
            ReadOnlyMemory<char> credential,
            CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                if (++_storeCalls == FailOnStoreCall)
                {
                    throw new IOException("simulated protected-store failure");
                }

                StoredSecrets.Add(new string(credential.Span));
                StoredReferences.Add(reference);
                AfterStoreCall?.Invoke(_storeCalls);
            }

            return Task.CompletedTask;
        }

        public Task<MachineCredentialReference> StoreAsync(
            ReadOnlyMemory<char> credential,
            CancellationToken cancellationToken)
        {
            var reference = new MachineCredentialReference($"machine:{Guid.CreateVersion7():N}");
            lock (_gate)
            {
                StoredSecrets.Add(new string(credential.Span));
                StoredReferences.Add(reference);
            }

            return Task.FromResult(reference);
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
            CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                RevokedReferences.Add(reference);
            }

            return Task.CompletedTask;
        }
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

    private sealed class RetryingUnitOfWork(Action reset) : IUnitOfWork
    {
        public async Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken)
        {
            await operation(cancellationToken);
            reset();
            await operation(cancellationToken);
        }

        public async Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken)
        {
            await operation(cancellationToken);
            reset();
            return await operation(cancellationToken);
        }
    }

    private sealed class ConcurrencyLosingUnitOfWork(Action publishWinner) : IUnitOfWork
    {
        public Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken) => operation(cancellationToken);

        public Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken)
        {
            publishWinner();
            return Task.FromException<T>(new UnitOfWorkConcurrencyException(
                new InvalidOperationException("lost optimistic concurrency race")));
        }
    }

    private sealed class ThrowingUnitOfWork(Exception failure) : IUnitOfWork
    {
        public Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken) => operation(cancellationToken);

        public Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken) =>
            Task.FromException<T>(failure);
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
