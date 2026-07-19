// ABOUTME: Verifies dedicated onboarding coordinates exact deployment, registration, health, and completion evidence.
// ABOUTME: Covers restart-safe secret reuse and confirms no second provider operation is scheduled.

using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Features.Onboarding;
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
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Operations;
using Event.ControlPlane.Domain.Registration;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class DedicatedOnboardingExecutionTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 12, 20, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task CleanupCompletion_PreservesReasonChangedWhileTheFileWasBeingDeleted()
    {
        var challenge = RegistrationChallenge.CreateSha256(
            Guid.CreateVersion7(),
            null,
            Guid.CreateVersion7(),
            SHA256.HashData(Encoding.UTF8.GetBytes("cleanup-reason-token")),
            RegistrationChallenge.MaximumAttempts,
            Now,
            Now.Add(RegistrationChallenge.MaximumLifetime));
        var challenges = new ChallengeRepository();
        await challenges.AddAsync(challenge, CancellationToken.None);
        var clock = new MutableClock(challenge.ExpiresAt.AddTicks(1));
        var secretStore = new RegistrationSecretStore(
            failFirstUse: false,
            onRevoke: () => challenge.RequestBootstrapSecretCleanup(
                RegistrationChallengeCleanupReason.ParentTerminated,
                clock.UtcNow));
        var processor = new RegistrationChallengeCleanupProcessor(
            challenges,
            secretStore,
            new ImmediateUnitOfWork(),
            new AuditWriter(),
            new UuidGenerator(),
            clock);

        var completed = await processor.TryCleanupAsync(
            challenge.Id,
            null,
            CancellationToken.None);

        await Assert.That(completed).IsTrue();
        await Assert.That(challenge.CleanupState)
            .IsEqualTo(RegistrationChallengeCleanupState.Completed);
        await Assert.That(challenge.CleanupReason)
            .IsEqualTo(RegistrationChallengeCleanupReason.ParentTerminated);
    }

    [Test]
    public async Task Coordinator_ReusesOneSecretAndCompletesExactSingleTenantInstance()
    {
        var fixture = CreateFixture();

        await fixture.ProcessAsync();
        await Assert.That(fixture.Operation.CurrentStep)
            .IsEqualTo(ProvisioningOperationSteps.PrepareDedicatedRegistration);

        await fixture.ProcessAsync();
        await Assert.That(fixture.SecretStore.CreateCount).IsEqualTo(1);
        await Assert.That(fixture.Operations.Values.Count).IsEqualTo(1);
        await Assert.That(fixture.Order.State).IsEqualTo(ClientOnboardingOrderState.WaitingForProvider);

        var child = fixture.Operations.Values.Single();
        child.AcquireLease("child", fixture.Clock.UtcNow, TimeSpan.FromMinutes(1));
        var childAttempt = Guid.CreateVersion7();
        child.StartAttempt(childAttempt, child.CurrentStep, "child", fixture.Clock.UtcNow);
        child.CompleteAttempt(childAttempt, "child", true, null, null, null, fixture.Clock.UtcNow);
        child.MarkSucceeded(
            "child",
            child.DesiredStateVersion,
            child.DesiredStateHash!,
            fixture.Clock.UtcNow);
        fixture.Resources.Seed(fixture.Deployment, fixture.Connection, child);

        await fixture.ProcessAsync();
        var instance = fixture.Instances.Value!;
        var challenge = fixture.Challenges.Value!;
        var tokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(fixture.SecretStore.Token));
        await Assert.That(challenge.TryConsume(tokenHash, fixture.Clock.UtcNow))
            .IsEqualTo(RegistrationChallengeResult.Consumed);
        instance.Register(
            new Uri(instance.PublicEndpoint, "/api/management/"),
            Guid.CreateVersion7(),
            fixture.Deployment.DesiredState.EventVersion,
            "1.0",
            Guid.CreateVersion7(),
            new string('9', 64),
            fixture.Clock.UtcNow);
        instance.RecordCompatibility(
            fixture.Deployment.DesiredState.EventVersion,
            InstanceCompatibilityState.Compatible,
            fixture.Clock.UtcNow);
        fixture.Credentials.Add(instance);
        fixture.EventClient.Instance = instance;

        await fixture.ProcessAsync();
        await Assert.That(fixture.SecretStore.Revoked).IsTrue();
        await fixture.ProcessAsync();
        await fixture.ProcessAsync();

        await Assert.That(fixture.Order.State).IsEqualTo(ClientOnboardingOrderState.Completed);
        await Assert.That(fixture.Order.ResultManagedInstanceId).IsEqualTo(instance.Id);
        await Assert.That(fixture.Operation.Status).IsEqualTo(ProvisioningOperationStatus.Succeeded);
        await Assert.That(fixture.Bindings.Values.Count).IsEqualTo(4);
        await Assert.That(fixture.Snapshots.Values).HasSingleItem();
        await Assert.That(fixture.SecretStore.CreateCount).IsEqualTo(1);
        await Assert.That(fixture.Operations.Values.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Coordinator_RetryAfterSecretCreationReusesChallengeAndSchedulesOneChild()
    {
        var fixture = CreateFixture(failFirstSecretUse: true);

        await fixture.ProcessAsync();
        await fixture.ProcessAsync();
        await Assert.That(fixture.Operation.Status).IsEqualTo(ProvisioningOperationStatus.Pending);
        await Assert.That(fixture.Operations.Values).IsEmpty();

        await fixture.ProcessAsync();

        await Assert.That(fixture.SecretStore.CreateCount).IsEqualTo(1);
        await Assert.That(fixture.Challenges.Value).IsNotNull();
        await Assert.That(fixture.Operations.Values).HasSingleItem();
        await Assert.That(fixture.Operation.CurrentStep)
            .IsEqualTo(ProvisioningOperationSteps.WaitForDedicatedProvisioning);
    }

    private static Fixture CreateFixture(bool failFirstSecretUse = false)
    {
        var partnerId = Guid.CreateVersion7();
        var customerId = Guid.CreateVersion7();
        var partner = PartnerAccount.Create(partnerId, "Partner", Now);
        var customer = CustomerAccount.Create(
            customerId,
            partnerId,
            "Customer",
            "customer-1",
            "partner-reference",
            Now);
        var connection = InfrastructureConnection.CreateCoolify(
            Guid.CreateVersion7(),
            partnerId,
            new Uri("https://coolify.example"),
            "team",
            "connector:01980e904a8070008000000000000001",
            [
                CoolifyTokenPermission.Read,
                CoolifyTokenPermission.ReadSensitive,
                CoolifyTokenPermission.Write,
                CoolifyTokenPermission.Deploy
            ],
            Now);
        connection.RecordSuccessfulValidation(
            "4.0.0",
            CoolifyCapabilityNames.SnapshotVersion,
            [
                CoolifyCapabilityNames.ProjectsRead,
                CoolifyCapabilityNames.EnvironmentsRead,
                CoolifyCapabilityNames.ServicesRead,
                CoolifyCapabilityNames.ServicesSensitiveRead,
                CoolifyCapabilityNames.ServersRead,
                CoolifyCapabilityNames.ProjectsWrite,
                CoolifyCapabilityNames.EnvironmentsWrite,
                CoolifyCapabilityNames.ServicesWrite,
                CoolifyCapabilityNames.ResourcesStartStop
            ],
            Now);
        var domains = EventDomainSettings.Create(
            new Uri("https://customer.example"),
            "customer.example",
            "admin.customer.example");
        var profileSecrets = CustomerProvisioningSecretReferences.Create(
            "secret://database/primary",
            "secret://setup/token",
            "secret://keycloak/client",
            null,
            null,
            null,
            null,
            null,
            null);
        var profile = CustomerProvisioningProfile.ForDedicatedInstance(
            InfrastructurePlacement.DedicatedServer,
            EventReleaseChannel.Stable,
            "1.2.3",
            EventResourceProfile.Standard,
            EventKeycloakMode.External,
            EventAuthorizationMode.Local,
            CustomerProvisioningStorageMode.LocalPersistent,
            EventEmailMode.Disabled,
            EventBackupProfile.Standard7Days,
            profileSecrets,
            domains,
            [EventModulePolicy.Create("events.core")]);
        var profileRevision = CustomerProvisioningProfileRevision.CreateDraft(
            Guid.CreateVersion7(),
            partnerId,
            customerId,
            1,
            profile,
            "operator",
            Now);
        profileRevision.Approve(profileRevision.ProfileHash, "operator", Now);
        var specification = EventDeploymentSpecification.Create(
            EventDeploymentMode.SingleTenant,
            InfrastructurePlacement.DedicatedServer,
            EventReleaseChannel.Stable,
            "1.2.3",
            domains,
            "server-uuid",
            null,
            EventResourceProfile.Standard,
            EventIdentitySettings.Create(
                EventKeycloakMode.External,
                new Uri("https://identity.example"),
                "ISLAMU"),
            EventStorageSettings.Create(EventStorageMode.LocalPersistent, null),
            EventEmailSettings.Create(EventEmailMode.Disabled, null, null),
            EventBackupProfile.Standard7Days,
            EventSecretReferences.Create(
                profileSecrets.DatabaseCredentials,
                profileSecrets.SetupToken,
                profileSecrets.KeycloakClientSecret,
                null,
                null,
                null,
                null,
                null));
        var deployment = EventDeployment.Create(
            Guid.CreateVersion7(),
            customerId,
            connection.Id,
            "Customer Event",
            specification,
            Now);
        var canonicalizer = new DeploymentSpecificationCanonicalizer();
        var (specificationJson, specificationHash) = canonicalizer.CanonicalizeSpecification(specification);
        var revision = EventDeploymentRevision.CreateDraft(
            Guid.CreateVersion7(),
            deployment.Id,
            deployment.DesiredStateVersion,
            specificationJson,
            specificationHash,
            "{\"schemaVersion\":1}",
            new string('2', 64),
            false,
            Now);
        revision.Approve(revision.SpecificationHash, revision.PreviewHash, Now);
        var requestHash = new string('3', 64);
        var previewHash = new string('4', 64);
        var preview = ClientOnboardingDedicatedPreview.Create(
            Guid.CreateVersion7(),
            partnerId,
            customerId,
            profileRevision.Id,
            profileRevision.ProfileHash,
            deployment.Id,
            revision.Id,
            revision.Revision,
            requestHash,
            revision.SpecificationHash,
            revision.PreviewHash,
            connection.Id,
            ClientOnboardingDedicatedEvidence.ComputeCapabilityHash(connection),
            specification.TargetServerUuid,
            previewHash,
            Now,
            Now.AddMinutes(15),
            Now);
        var order = ClientOnboardingOrder.Create(
            Guid.CreateVersion7(),
            partnerId,
            customerId,
            "erp",
            "customer-1",
            ClientFulfillmentSelection.ForDedicatedInstance(InfrastructurePlacement.DedicatedServer),
            profileRevision.Id,
            new ClientOnboardingExecutionBinding(
                preview.Id,
                preview.ProfileHash,
                preview.SpecificationHash,
                preview.PreviewHash,
                deployment.Id,
                revision.Id,
                revision.Revision,
                revision.SpecificationHash,
                revision.PreviewHash),
            requestHash,
            "partner-machine",
            Now);
        order.MarkPreviewed(Now);
        order.AwaitApproval(Now);
        order.Approve(Now);
        var operation = ProvisioningOperation.CreateDedicatedOnboarding(
            Guid.CreateVersion7(),
            order.Id,
            revision.Revision,
            revision.SpecificationHash,
            revision.PreviewHash,
            Guid.CreateVersion7(),
            "correlation",
            Now);
        order.StartExecution(operation.Id, Now);

        var clock = new MutableClock(Now);
        var instances = new InstanceRepository();
        var operations = new OperationRepository(deployment, order, operation);
        var resources = new ResourceRepository();
        var bindings = new BindingRepository();
        var challenges = new ChallengeRepository();
        var credentials = new CredentialRepository();
        var snapshots = new SnapshotRepository();
        var secretStore = new RegistrationSecretStore(failFirstSecretUse);
        var unitOfWork = new ImmediateUnitOfWork();
        var auditWriter = new AuditWriter();
        var uuidGenerator = new UuidGenerator();
        var cleanup = new RegistrationChallengeCleanupProcessor(
            challenges,
            secretStore,
            unitOfWork,
            auditWriter,
            uuidGenerator,
            clock);
        var eventClient = DispatchProxy.Create<IEventManagementClient, EventManagementProxy>();
        var eventProxy = (EventManagementProxy)(object)eventClient;
        var orderRepository = new OrderRepository(order, operation);
        var profileRepository = new ProfileRepository(profileRevision);
        var deploymentRepository = new DeploymentRepository(deployment);
        var partnerRepository = new PartnerRepository(partner);
        var customerRepository = new CustomerRepository(customer);
        var capacity = CapacityPolicyTestFixtures.Create(
            partnerRepository,
            customerRepository,
            instances,
            operations,
            orderRepository,
            profileRepository);
        var processor = new ProvisioningOperationProcessor(
            new CoordinatorLeaseManager(operation),
            operations,
            resources,
            deploymentRepository,
            new RevisionRepository(revision),
            instances,
            bindings,
            new ConnectionRepository(connection),
            Throwing<ICoolifyClient>(),
            Throwing<IEventStackManifestBuilder>(),
            canonicalizer,
            unitOfWork,
            auditWriter,
            uuidGenerator,
            clock,
            orderRepository,
            WebhookPublicationTestFactory.CreateEnqueuer(),
            null,
            profileRepository,
            null,
            credentials,
            snapshots,
            eventClient,
            null,
            new DedicatedPreviewRepository(preview),
            challenges,
            secretStore,
            new RegistrationEndpoint(),
            cleanup,
            customerAccounts: customerRepository,
            commercialAttributions: new InMemoryCommercialAttributionRepository(),
            partnerAccounts: partnerRepository,
            capacity: capacity);
        return new(
            processor,
            operation,
            order,
            deployment,
            connection,
            clock,
            instances,
            operations,
            resources,
            bindings,
            challenges,
            credentials,
            snapshots,
            secretStore,
            eventProxy);
    }

    private sealed record Fixture(
        ProvisioningOperationProcessor Processor,
        ProvisioningOperation Operation,
        ClientOnboardingOrder Order,
        EventDeployment Deployment,
        InfrastructureConnection Connection,
        MutableClock Clock,
        InstanceRepository Instances,
        OperationRepository Operations,
        ResourceRepository Resources,
        BindingRepository Bindings,
        ChallengeRepository Challenges,
        CredentialRepository Credentials,
        SnapshotRepository Snapshots,
        RegistrationSecretStore SecretStore,
        EventManagementProxy EventClient)
    {
        public async Task ProcessAsync()
        {
            if (Operation.NextAttemptAt is { } next && next > Clock.UtcNow)
            {
                Clock.Value = next;
            }

            await Assert.That(await Processor.TryProcessNextAsync(
                "coordinator",
                new ProvisioningExecutionSettings(
                    TimeSpan.FromMinutes(1),
                    TimeSpan.FromSeconds(1),
                    TimeSpan.FromSeconds(10)),
                CancellationToken.None)).IsTrue();
        }
    }

    private class EventManagementProxy : DispatchProxy
    {
        public ManagedEventInstance? Instance { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            var instance = Instance ?? throw new InvalidOperationException("The Event instance is unavailable.");
            return targetMethod!.Name switch
            {
                nameof(IEventManagementClient.GetStatusAsync) => Task.FromResult(
                    CommandResult<EventInstanceStatus>.Succeeded(new(
                        instance.EventInstanceId!.Value,
                        EventDeploymentMode.SingleTenant,
                        instance.EventVersion!,
                        instance.ManagementApiVersion!,
                        "Registered",
                        InstanceHealthState.Healthy,
                        Now))),
                nameof(IEventManagementClient.GetUpgradePostflightAsync) => Task.FromResult(
                    CommandResult<EventUpgradePostflight>.Succeeded(new(
                        instance.Id,
                        instance.EventInstanceId!.Value,
                        EventDeploymentMode.SingleTenant,
                        instance.EventVersion!,
                        instance.EventVersion!,
                        instance.ManagementApiVersion!,
                        instance.ManagementApiVersion!,
                        "Registered",
                        InstanceHealthState.Healthy,
                        true,
                        [],
                        Now))),
                _ => throw new InvalidOperationException($"Unexpected Event call {targetMethod.Name}.")
            };
        }
    }

    private sealed class RegistrationSecretStore(bool failFirstUse, Action? onRevoke = null)
        : IRegistrationBootstrapSecretStore
    {
        private bool _created;
        private bool _failNextUse = failFirstUse;
        public string Token { get; } = new('7', 64);
        public int CreateCount { get; private set; }
        public bool Revoked { get; private set; }

        public Task<TResult> UseOrCreateAsync<TResult>(
            Guid challengeId,
            UseCredentialAsync<TResult> useSecret,
            CancellationToken cancellationToken)
        {
            if (!_created)
            {
                _created = true;
                CreateCount++;
            }

            if (_failNextUse)
            {
                _failNextUse = false;
                throw new IOException("Simulated crash after encrypted secret creation.");
            }

            return useSecret(Token.AsMemory(), cancellationToken);
        }

        public Task<TResult> UseAsync<TResult>(
            Guid challengeId,
            UseCredentialAsync<TResult> useSecret,
            CancellationToken cancellationToken) =>
            useSecret(Token.AsMemory(), cancellationToken);

        public Task RevokeAsync(Guid challengeId, CancellationToken cancellationToken)
        {
            Revoked = true;
            onRevoke?.Invoke();
            return Task.CompletedTask;
        }
    }

    private sealed class EventManagementCredentialStore : IMachineCredentialStore
    {
        public Task<MachineCredentialReference> StoreAsync(ReadOnlyMemory<char> credential, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<TResult> UseAsync<TResult>(MachineCredentialReference reference, UseCredentialAsync<TResult> useCredential, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<MachineCredentialReference> RotateAsync(MachineCredentialReference reference, ReadOnlyMemory<char> replacement, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task RevokeAsync(MachineCredentialReference reference, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class RegistrationEndpoint : IControlPlaneRegistrationEndpoint
    {
        public Uri BaseUri { get; } = new("https://control-plane.example");
    }

    private sealed class CoordinatorLeaseManager(ProvisioningOperation operation) : IOperationLeaseManager
    {
        public Task<ProvisioningOperation?> TryClaimNextAsync(string leaseOwner, DateTimeOffset claimedAt, TimeSpan leaseDuration, CancellationToken cancellationToken)
        {
            if (operation.Status != ProvisioningOperationStatus.Pending || operation.NextAttemptAt > claimedAt)
            {
                return Task.FromResult<ProvisioningOperation?>(null);
            }

            operation.AcquireLease(leaseOwner, claimedAt, leaseDuration);
            return Task.FromResult<ProvisioningOperation?>(operation);
        }

        public Task<bool> HeartbeatAsync(Guid operationId, string leaseOwner, DateTimeOffset heartbeatAt, TimeSpan leaseDuration, CancellationToken cancellationToken) =>
            Task.FromResult(true);
        public Task<bool> ReleaseAsync(Guid operationId, string leaseOwner, DateTimeOffset releasedAt, CancellationToken cancellationToken) =>
            Task.FromResult(true);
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
            Task.FromResult<PartnerAccount?>(partner.Id == id ? partner : null);

        public Task<PartnerAccount?> GetActiveAsync(CancellationToken cancellationToken) =>
            Task.FromResult<PartnerAccount?>(partner.Status == AccountStatus.Active ? partner : null);

        public Task AddAsync(PartnerAccount value, CancellationToken cancellationToken) =>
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
            IQuerySpecification<CustomerAccount> specification,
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

    private sealed class OperationRepository(
        EventDeployment deployment,
        ClientOnboardingOrder onboardingOrder,
        ProvisioningOperation rootOperation) : IProvisioningOperationRepository
    {
        public List<ProvisioningOperation> Values { get; } = [];
        public Task<int> CountActiveAsync(CancellationToken cancellationToken) =>
            Task.FromResult(ActiveLogicalOperations().Count());
        public Task<int> CountActiveByDeploymentAsync(
            Guid deploymentId,
            CancellationToken cancellationToken) =>
            Task.FromResult(ActiveLogicalOperations().Count(value =>
                DeploymentId(value) == deploymentId));
        public Task<int> GetMaximumActiveByDeploymentAsync(CancellationToken cancellationToken) =>
            Task.FromResult(ActiveLogicalOperations()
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
            var matches = AllOperations()
                .Where(value => value.DeploymentId == deployment.Id
                        && deployment.CustomerAccountId == customerAccountId
                    || value.ClientOnboardingOrderId == onboardingOrder.Id
                        && onboardingOrder.CustomerAccountId == customerAccountId)
                .OrderByDescending(value => value.UpdatedAt)
                .ThenBy(value => value.Id)
                .ToArray();
            return Task.FromResult(new PaginatedResult<ProvisioningOperation>(
                matches.Skip(page.Offset).Take(page.PageSize).ToArray(),
                page.PageNumber,
                page.PageSize,
                matches.LongLength));
        }
        public Task<ProvisioningOperation?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(AllOperations().SingleOrDefault(value => value.Id == id));
        public Task<ProvisioningOperation?> GetByIdempotencyRecordIdAsync(Guid idempotencyRecordId, CancellationToken cancellationToken) =>
            Task.FromResult<ProvisioningOperation?>(null);
        public Task<ProvisioningOperation?> GetByDeploymentRevisionAsync(Guid deploymentId, long approvedRevision, CancellationToken cancellationToken) =>
            Task.FromResult(Values.SingleOrDefault(value => value.DeploymentId == deploymentId && value.ApprovedRevision == approvedRevision));
        public Task<ProvisioningOperation?> GetActiveByManagedInstanceAsync(Guid managedEventInstanceId, CancellationToken cancellationToken) =>
            Task.FromResult<ProvisioningOperation?>(null);
        public Task<ProvisioningOperation?> GetLatestManagedInstanceLifecycleAsync(Guid managedEventInstanceId, CancellationToken cancellationToken) =>
            Task.FromResult(Values.Where(value => value.ManagedEventInstanceId == managedEventInstanceId && value.Kind is ProvisioningOperationKind.Restart or ProvisioningOperationKind.Redeploy).OrderByDescending(value => value.CreatedAt).FirstOrDefault());
        public Task<PaginatedResult<ProvisioningOperation>> ListAsync(IQuerySpecification<ProvisioningOperation> specification, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task AddAsync(ProvisioningOperation operation, CancellationToken cancellationToken)
        {
            Values.Add(operation);
            return Task.CompletedTask;
        }

        private static bool IsActive(ProvisioningOperation operation) =>
            operation.Status is ProvisioningOperationStatus.Pending
                or ProvisioningOperationStatus.Running;

        private IEnumerable<ProvisioningOperation> AllOperations() =>
            Values.Prepend(rootOperation);

        private IEnumerable<ProvisioningOperation> ActiveLogicalOperations() =>
            AllOperations()
                .Where(IsActive)
                .Where(value => value.Id != onboardingOrder.EventDeploymentProvisioningOperationId
                    || onboardingOrder.CurrentOperationId != rootOperation.Id
                    || rootOperation.ClientOnboardingOrderId != onboardingOrder.Id
                    || !IsActive(rootOperation));

        private Guid? DeploymentId(ProvisioningOperation operation) =>
            operation.DeploymentId
            ?? (operation.ClientOnboardingOrderId == onboardingOrder.Id
                ? onboardingOrder.DedicatedDeploymentId
                : null);
    }

    private sealed class InstanceRepository : IManagedEventInstanceRepository
    {
        public ManagedEventInstance? Value { get; private set; }
        public Task<int> CountByCustomerAsync(
            Guid customerAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Value?.CustomerAccountId == customerAccountId ? 1 : 0);
        public Task<int> CountActiveByCustomerAsync(
            Guid customerAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Value?.CustomerAccountId == customerAccountId
                && Value.RegistrationState != InstanceRegistrationState.Revoked
                    ? 1
                    : 0);
        public Task<ManagedEventInstance?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Value?.Id == id ? Value : null);
        public Task<ManagedEventInstance?> GetByDeploymentIdAsync(Guid deploymentId, CancellationToken cancellationToken) =>
            Task.FromResult(Value?.DeploymentId == deploymentId ? Value : null);
        public Task<ManagedEventInstance?> GetByPublicEndpointAsync(Uri publicEndpoint, CancellationToken cancellationToken) =>
            Task.FromResult<ManagedEventInstance?>(null);
        public Task<PaginatedResult<ManagedEventInstance>> ListAsync(IQuerySpecification<ManagedEventInstance> specification, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task AddAsync(ManagedEventInstance instance, CancellationToken cancellationToken)
        {
            Value = instance;
            return Task.CompletedTask;
        }
    }

    private sealed class ResourceRepository : IDeploymentProviderResourceRepository
    {
        private readonly List<DeploymentProviderResource> _values = [];
        public Task<DeploymentProviderResource?> GetAsync(Guid deploymentId, DeploymentProviderResourceKind kind, string logicalKey, CancellationToken cancellationToken) =>
            Task.FromResult(_values.SingleOrDefault(value => value.DeploymentId == deploymentId && value.Kind == kind && value.LogicalKey == logicalKey));
        public Task<IReadOnlyList<DeploymentProviderResource>> ListByDeploymentAsync(Guid deploymentId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DeploymentProviderResource>>(_values.Where(value => value.DeploymentId == deploymentId).ToArray());
        public Task AddAsync(DeploymentProviderResource resource, CancellationToken cancellationToken)
        {
            _values.Add(resource);
            return Task.CompletedTask;
        }

        public void Seed(EventDeployment deployment, InfrastructureConnection connection, ProvisioningOperation child)
        {
            _values.Add(DeploymentProviderResource.Create(Guid.CreateVersion7(), deployment.Id, connection.Id, DeploymentProviderResourceKind.Project, "project", "project-uuid", ProviderResourceOwnership.CreatedByControlPlane, child.Id, Now));
            _values.Add(DeploymentProviderResource.Create(Guid.CreateVersion7(), deployment.Id, connection.Id, DeploymentProviderResourceKind.Environment, "environment", "environment-uuid", ProviderResourceOwnership.CreatedByControlPlane, child.Id, Now));
            _values.Add(DeploymentProviderResource.Create(Guid.CreateVersion7(), deployment.Id, connection.Id, DeploymentProviderResourceKind.Service, "service", "service-uuid", ProviderResourceOwnership.CreatedByControlPlane, child.Id, Now));
        }
    }

    private sealed class BindingRepository : IManagedInstanceProviderResourceBindingRepository
    {
        public List<ManagedInstanceProviderResourceBinding> Values { get; } = [];
        public Task<IReadOnlyList<ManagedInstanceProviderResourceBinding>> ListByInstanceAsync(Guid managedEventInstanceId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ManagedInstanceProviderResourceBinding>>(Values.Where(value => value.ManagedEventInstanceId == managedEventInstanceId).ToArray());
        public Task AddAsync(ManagedInstanceProviderResourceBinding binding, CancellationToken cancellationToken)
        {
            Values.Add(binding);
            return Task.CompletedTask;
        }
    }

    private sealed class ChallengeRepository : IRegistrationChallengeRepository
    {
        public RegistrationChallenge? Value { get; private set; }
        public Task<RegistrationChallenge?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Value?.Id == id ? Value : null);
        public Task<RegistrationChallenge?> GetActiveByInstanceIdAsync(Guid managedEventInstanceId, CancellationToken cancellationToken) =>
            Task.FromResult(Value is { Status: RegistrationChallengeStatus.Active } && Value.ManagedEventInstanceId == managedEventInstanceId ? Value : null);
        public Task AddAsync(RegistrationChallenge challenge, CancellationToken cancellationToken)
        {
            Value = challenge;
            return Task.CompletedTask;
        }
    }

    private sealed class CredentialRepository : IMachineCredentialMetadataRepository
    {
        private MachineCredentialMetadata? _value;
        public void Add(ManagedEventInstance instance) => _value = MachineCredentialMetadata.Create(Guid.CreateVersion7(), instance.Id, MachineCredentialDirection.ControlPlaneToEvent, "key", "machine:01980e904a8070008000000000000002", "fingerprint", ["event-management:read", "event-management:write"], Now, Now.AddDays(1));
        public Task<MachineCredentialMetadata?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(_value?.Id == id ? _value : null);
        public Task<MachineCredentialMetadata?> GetActiveByDirectionAsync(Guid managedEventInstanceId, MachineCredentialDirection direction, DateTimeOffset activeAt, CancellationToken cancellationToken) => Task.FromResult(_value is not null && _value.ManagedEventInstanceId == managedEventInstanceId && _value.Direction == direction ? _value : null);
        public Task<IReadOnlyList<MachineCredentialMetadata>> ListByInstanceIdAsync(Guid managedEventInstanceId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<MachineCredentialMetadata>>(_value is null ? [] : [_value]);
        public Task AddAsync(MachineCredentialMetadata credential, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class SnapshotRepository : IInstanceSnapshotRepository
    {
        public List<InstanceSnapshot> Values { get; } = [];
        public Task<InstanceSnapshot?> GetLatestAsync(Guid managedEventInstanceId, CancellationToken cancellationToken) => Task.FromResult(Values.LastOrDefault());
        public Task AddAsync(InstanceSnapshot snapshot, CancellationToken cancellationToken)
        {
            Values.Add(snapshot);
            return Task.CompletedTask;
        }
    }

    private sealed class OrderRepository(
        ClientOnboardingOrder order,
        ProvisioningOperation rootOperation) : IClientOnboardingOrderRepository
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
        public Task<int> CountActiveDedicatedReservationsByCustomerAsync(
            Guid partnerAccountId,
            Guid customerAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(IsActiveReservation(partnerAccountId, customerAccountId,
                order.Id, rootOperation.Id) ? 1 : 0);
        public Task<bool> HasActiveDedicatedReservationAsync(
            Guid partnerAccountId,
            Guid customerAccountId,
            Guid orderId,
            Guid rootOperationId,
            CancellationToken cancellationToken) =>
            Task.FromResult(IsActiveReservation(
                partnerAccountId, customerAccountId, orderId, rootOperationId));
        public Task<ClientOnboardingOrder?> GetAsync(Guid partnerAccountId, Guid orderId, CancellationToken cancellationToken) => Task.FromResult(order.Id == orderId ? order : null);
        public Task<ClientOnboardingOrder?> GetByExternalReferenceAsync(Guid partnerAccountId, string externalSource, string externalReference, CancellationToken cancellationToken) => Task.FromResult<ClientOnboardingOrder?>(null);
        public Task<ClientOnboardingOrder?> GetByOperationIdAsync(Guid operationId, CancellationToken cancellationToken) => Task.FromResult(order.CurrentOperationId == operationId ? order : null);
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
        public Task<bool> TryAddAsync(ClientOnboardingOrder value, CancellationToken cancellationToken) => throw new NotSupportedException();

        private bool IsActiveReservation(
            Guid partnerAccountId,
            Guid customerAccountId,
            Guid orderId,
            Guid rootOperationId) =>
            order.Id == orderId
            && order.PartnerAccountId == partnerAccountId
            && order.CustomerAccountId == customerAccountId
            && order.FulfillmentMode == ClientFulfillmentMode.DedicatedInstance
            && order.PreparedManagedInstanceId is null
            && order.CurrentOperationId == rootOperationId
            && rootOperation.Id == rootOperationId
            && rootOperation.ClientOnboardingOrderId == order.Id
            && rootOperation.Status is ProvisioningOperationStatus.Pending
                or ProvisioningOperationStatus.Running;
    }

    private sealed class DedicatedPreviewRepository(ClientOnboardingDedicatedPreview preview) : IClientOnboardingDedicatedPreviewRepository
    {
        public Task<ClientOnboardingDedicatedPreview?> GetAsync(Guid partnerAccountId, Guid previewId, CancellationToken cancellationToken) => Task.FromResult(preview.PartnerAccountId == partnerAccountId && preview.Id == previewId ? preview : null);
        public Task AddAsync(ClientOnboardingDedicatedPreview value, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class ProfileRepository(CustomerProvisioningProfileRevision profile) : ICustomerProvisioningProfileRevisionRepository
    {
        public Task<int> CountByCustomerAsync(Guid partnerAccountId, Guid customerAccountId, CancellationToken cancellationToken) =>
            Task.FromResult(profile.PartnerAccountId == partnerAccountId && profile.CustomerAccountId == customerAccountId ? 1 : 0);
        public Task<CustomerProvisioningProfileRevision?> GetAsync(Guid partnerAccountId, Guid customerAccountId, long revision, CancellationToken cancellationToken) => Task.FromResult(profile.Revision == revision ? profile : null);
        public Task<CustomerProvisioningProfileRevision?> GetLatestAsync(Guid partnerAccountId, Guid customerAccountId, CancellationToken cancellationToken) => Task.FromResult<CustomerProvisioningProfileRevision?>(profile);
        public Task<IReadOnlyList<CustomerProvisioningProfileRevision>> ListAsync(Guid partnerAccountId, Guid customerAccountId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<CustomerProvisioningProfileRevision>>([profile]);
        public Task<bool> TryAddAsync(CustomerProvisioningProfileRevision revision, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class DeploymentRepository(EventDeployment deployment) : IEventDeploymentRepository
    {
        public Task<EventDeployment?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(deployment.Id == id ? deployment : null);
        public Task<PaginatedResult<EventDeployment>> ListAsync(IQuerySpecification<EventDeployment> specification, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task AddAsync(EventDeployment value, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class RevisionRepository(EventDeploymentRevision revision) : IEventDeploymentRevisionRepository
    {
        public Task<EventDeploymentRevision?> GetAsync(Guid deploymentId, long number, CancellationToken cancellationToken) => Task.FromResult(revision.DeploymentId == deploymentId && revision.Revision == number ? revision : null);
        public Task<EventDeploymentRevision?> GetLatestAsync(Guid deploymentId, CancellationToken cancellationToken) => Task.FromResult(revision.DeploymentId == deploymentId ? revision : null);
        public Task AddAsync(EventDeploymentRevision value, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class ConnectionRepository(InfrastructureConnection connection) : IInfrastructureConnectionRepository
    {
        public Task<InfrastructureConnection?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(connection.Id == id ? connection : null);
        public Task<PaginatedResult<InfrastructureConnection>> ListAsync(IQuerySpecification<InfrastructureConnection> specification, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task AddAsync(InfrastructureConnection value, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class ImmediateUnitOfWork : IUnitOfWork
    {
        public Task ExecuteInTransactionAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken) => operation(cancellationToken);
        public Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken) => operation(cancellationToken);
    }

    private sealed class AuditWriter : IAuditWriter
    {
        public Task AppendAsync(AuditEntry auditEntry, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class MutableClock(DateTimeOffset value) : IClock
    {
        public DateTimeOffset Value { get; set; } = value;
        public DateTimeOffset UtcNow => Value;
    }

    private sealed class UuidGenerator : IUuidGenerator
    {
        public Guid New() => Guid.CreateVersion7();
    }

    private class ThrowingProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            throw new InvalidOperationException($"Unexpected call {targetMethod?.Name}.");
    }

    private static T Throwing<T>() where T : class =>
        DispatchProxy.Create<T, ThrowingProxy>();
}
