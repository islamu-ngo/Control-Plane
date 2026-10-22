// ABOUTME: Verifies latest deployment-operation reads remain owner-scoped and direct-operation only.
// ABOUTME: Rejects absent, cross-partner, and onboarding-child work without replaying provisioning.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Features.Operations;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Operations;

namespace Event.ControlPlane.Application.UnitTests;

[Category("EventCompatibilityRefusal")]
public sealed class LatestDeploymentProvisioningOperationTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 7, 19, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task OwnedDeployment_ReturnsTheRepositorysDirectOperationWithoutAddingWork()
    {
        var fixture = CreateFixture();
        var direct = ProvisioningOperation.CreateProvision(
            Guid.Parse("01980b25-6400-7000-8000-000000000451"),
            fixture.Deployment.Id,
            1,
            1,
            new string('1', 64),
            new string('2', 64),
            Guid.Parse("01980b25-6400-7000-8000-000000000452"),
            "correlation",
            Now);
        fixture.Operations.Latest = direct;

        var result = await fixture.Handler.Handle(
            new GetLatestDeploymentProvisioningOperationQuery(fixture.Deployment.Id),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value!.Id).IsEqualTo(direct.Id);
        await Assert.That(fixture.Operations.AddCount).IsEqualTo(0);
    }

    [Test]
    public async Task CrossPartnerDeployment_FailsClosedBeforeReadingOperations()
    {
        var fixture = CreateFixture(customerPartnerId: Guid.CreateVersion7());

        var result = await fixture.Handler.Handle(
            new GetLatestDeploymentProvisioningOperationQuery(fixture.Deployment.Id),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("deployment_not_found");
        await Assert.That(fixture.Operations.LatestReads).IsEqualTo(0);
    }

    [Test]
    public async Task InternalOnboardingChildReturnedByRepository_IsRejected()
    {
        var fixture = CreateFixture();
        fixture.Operations.Latest = ProvisioningOperation.CreateInternalProvision(
            Guid.Parse("01980b25-6400-7000-8000-000000000453"),
            fixture.Deployment.Id,
            2,
            2,
            new string('3', 64),
            new string('4', 64),
            "onboarding-correlation",
            Now.AddMinutes(1));

        var result = await fixture.Handler.Handle(
            new GetLatestDeploymentProvisioningOperationQuery(fixture.Deployment.Id),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("operation_not_found");
        await Assert.That(fixture.Operations.AddCount).IsEqualTo(0);
    }

    private static Fixture CreateFixture(Guid? customerPartnerId = null)
    {
        var partnerId = Guid.Parse("01980b25-6400-7000-8000-000000000454");
        var customerId = Guid.Parse("01980b25-6400-7000-8000-000000000455");
        var connectionId = Guid.Parse("01980b25-6400-7000-8000-000000000456");
        var partner = PartnerAccount.Create(partnerId, "Partner", Now);
        var customer = CustomerAccount.Create(
            customerId,
            customerPartnerId ?? partnerId,
            "Customer",
            null,
            null,
            Now);
        var connection = InfrastructureConnection.CreateCoolify(
            connectionId,
            partnerId,
            new Uri("https://coolify.invalid"),
            "team",
            "connector:01980b25640070008000000000000457",
            [CoolifyTokenPermission.Read],
            Now);
        var deployment = EventDeployment.Create(
            Guid.Parse("01980b25-6400-7000-8000-000000000458"),
            customerId,
            connectionId,
            "Deployment",
            Specification(),
            Now);
        var operations = new OperationRepository();
        var access = new ActivePartnerDeploymentAccess(
            new PartnerRepository(partner),
            new CustomerRepository(customer),
            new ConnectionRepository(connection),
            new DeploymentRepository(deployment));
        return new(
            deployment,
            operations,
            new LatestDeploymentProvisioningOperationQueryHandler(access, operations));
    }

    private static EventDeploymentSpecification Specification() =>
        EventDeploymentSpecification.Create(
            EventDeploymentMode.SingleTenant,
            InfrastructurePlacement.ExistingManagedResources,
            EventReleaseChannel.Stable,
            "1.0.0",
            EventDomainSettings.Create(
                new Uri("https://event.invalid"),
                "event.invalid",
                null),
            "server",
            "project",
            EventResourceProfile.Small,
            EventIdentitySettings.Create(
                EventKeycloakMode.External,
                new Uri("https://identity.invalid"),
                "ISLAMU"),
            EventStorageSettings.Create(EventStorageMode.LocalPersistent, null),
            EventEmailSettings.Create(EventEmailMode.Disabled, null, null),
            EventBackupProfile.Standard7Days,
            EventSecretReferences.Create(
                "secret://database/primary",
                "secret://setup/token",
                "secret://keycloak/client",
                null,
                null,
                null,
                null,
                null));

    private sealed record Fixture(
        EventDeployment Deployment,
        OperationRepository Operations,
        LatestDeploymentProvisioningOperationQueryHandler Handler);

    private sealed class PartnerRepository(PartnerAccount partner) : IPartnerAccountRepository
    {
        public Task<PartnerAccount?> GetActiveAsync(CancellationToken cancellationToken) =>
            Task.FromResult<PartnerAccount?>(partner);
        public Task<PartnerAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<PartnerAccount?>(id == partner.Id ? partner : null);
        public Task AcquireCapacityLockAsync(Guid partnerAccountId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task AddAsync(PartnerAccount partnerAccount, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class CustomerRepository(CustomerAccount customer) : ICustomerAccountRepository
    {
        public Task<CustomerAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<CustomerAccount?>(id == customer.Id ? customer : null);
        public Task<int> CountActiveAsync(Guid partnerAccountId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<PaginatedResult<CustomerAccount>> ListAsync(
            IQuerySpecification<CustomerAccount> specification,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task AddAsync(CustomerAccount customerAccount, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class ConnectionRepository(InfrastructureConnection connection)
        : IInfrastructureConnectionRepository
    {
        public Task<InfrastructureConnection?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<InfrastructureConnection?>(id == connection.Id ? connection : null);
        public Task<PaginatedResult<InfrastructureConnection>> ListAsync(
            IQuerySpecification<InfrastructureConnection> specification,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task AddAsync(InfrastructureConnection value, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class DeploymentRepository(EventDeployment deployment) : IEventDeploymentRepository
    {
        public Task<EventDeployment?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<EventDeployment?>(id == deployment.Id ? deployment : null);
        public Task<PaginatedResult<EventDeployment>> ListAsync(
            IQuerySpecification<EventDeployment> specification,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task AddAsync(EventDeployment value, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class OperationRepository : IProvisioningOperationRepository
    {
        public ProvisioningOperation? Latest { get; set; }
        public int LatestReads { get; private set; }
        public int AddCount { get; private set; }

        public Task<ProvisioningOperation?> GetLatestDirectByDeploymentAsync(
            Guid deploymentId,
            CancellationToken cancellationToken)
        {
            LatestReads++;
            return Task.FromResult(Latest);
        }

        public Task AddAsync(ProvisioningOperation operation, CancellationToken cancellationToken)
        {
            AddCount++;
            return Task.CompletedTask;
        }

        public Task<int> CountActiveAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<int> CountActiveByDeploymentAsync(Guid deploymentId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<int> GetMaximumActiveByDeploymentAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<PaginatedResult<ProvisioningOperation>> ListByCustomerAsync(
            Guid customerAccountId,
            PageRequest page,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ProvisioningOperation?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<ProvisioningOperation?> GetByIdempotencyRecordIdAsync(
            Guid idempotencyRecordId,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ProvisioningOperation?> GetByDeploymentRevisionAsync(
            Guid deploymentId,
            long approvedRevision,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ProvisioningOperation?> GetActiveByManagedInstanceAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ProvisioningOperation?> GetLatestManagedInstanceLifecycleAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PaginatedResult<ProvisioningOperation>> ListAsync(
            IQuerySpecification<ProvisioningOperation> specification,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
