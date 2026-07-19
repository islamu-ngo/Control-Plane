// ABOUTME: Verifies support-grant use authorization is re-evaluated inside every transaction attempt.
// ABOUTME: Prevents retried use audits from relying on detached or stale grant state.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Features.Support;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Operations;
using Event.ControlPlane.Domain.Support;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class SupportGrantUseCommandHandlerTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 7, 18, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid PartnerId =
        Guid.Parse("01982db0-c800-7000-8000-000000000001");
    private static readonly Guid CustomerId =
        Guid.Parse("01982db0-c800-7000-8000-000000000002");
    private static readonly Guid InstanceId =
        Guid.Parse("01982db0-c800-7000-8000-000000000003");
    private static readonly Guid GrantId =
        Guid.Parse("01982db0-c800-7000-8000-000000000004");

    [Test]
    public async Task RetriedUse_ReloadsRevokedGrantAndRejectsStaleAudit()
    {
        var activeGrant = CreateGrant();
        var revokedGrant = CreateGrant();
        revokedGrant.Revoke("revoking-operator", "Incident resolved", Now.AddMinutes(-1));
        var grants = new SupportGrantRepository(activeGrant);
        var audits = new RecordingAuditWriter();
        var handler = CreateHandler(
            grants,
            audits,
            new RetryingUnitOfWork(() =>
            {
                audits.Entries.Clear();
                grants.Replace(revokedGrant);
            }));

        var result = await handler.Handle(
            new AuthorizeSupportGrantInstanceActionCommand(
                GrantId,
                InstanceId,
                SupportGrantAction.ReadManagedInstance),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("support_grant_action_not_allowed");
        await Assert.That(grants.ReloadedIds).IsEquivalentTo([GrantId, GrantId]);
        await Assert.That(audits.Entries).IsEmpty();
    }

    private static SupportGrantUseCommandHandler CreateHandler(
        SupportGrantRepository grants,
        RecordingAuditWriter audits,
        IUnitOfWork unitOfWork)
    {
        var partner = PartnerAccount.Create(PartnerId, "ISLAMU", Now.AddHours(-2));
        var customer = CustomerAccount.Create(
            CustomerId,
            PartnerId,
            "ISLAMU",
            null,
            null,
            Now.AddHours(-2));
        var instance = ManagedEventInstance.CreateAdopted(
            InstanceId,
            CustomerId,
            "ISLAMU Event Production",
            EventDeploymentMode.SingleTenant,
            ManagedEventEnvironment.Production,
            new Uri("https://events.islamu.example"),
            Now.AddHours(-1));
        var access = new ActivePartnerManagedInstanceAccess(
            new PartnerRepository(partner),
            new CustomerRepository(customer),
            new ManagedInstanceRepository(instance),
            new InfrastructureRepository());
        return new(
            access,
            new ProvisioningOperationRepository(),
            grants,
            unitOfWork,
            audits,
            new HumanActor(),
            new RequestContext(),
            new UuidGenerator(),
            new Clock());
    }

    private static SupportGrant CreateGrant() =>
        SupportGrant.Create(
            GrantId,
            PartnerId,
            CustomerId,
            InstanceId,
            "operator-123",
            "TICKET-123",
            "Investigate production incident",
            SupportAccessMode.ReadOnly,
            [SupportGrantAction.ReadManagedInstance],
            Now.AddMinutes(-30),
            Now.AddHours(1),
            Now.AddHours(-1));

    private sealed class RetryingUnitOfWork(Action betweenAttempts) : IUnitOfWork
    {
        public async Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken)
        {
            await operation(cancellationToken);
            betweenAttempts();
            await operation(cancellationToken);
        }

        public async Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken)
        {
            await operation(cancellationToken);
            betweenAttempts();
            return await operation(cancellationToken);
        }
    }

    private sealed class SupportGrantRepository(SupportGrant grant) : ISupportGrantRepository
    {
        private SupportGrant _grant = grant;
        public List<Guid> ReloadedIds { get; } = [];

        public Task<SupportGrant?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<SupportGrant?>(_grant.Id == id ? _grant : null);

        public Task<SupportGrant?> ReloadAsync(Guid id, CancellationToken cancellationToken)
        {
            ReloadedIds.Add(id);
            return GetByIdAsync(id, cancellationToken);
        }

        public Task<PaginatedResult<SupportGrant>> ListAsync(
            IQuerySpecification<SupportGrant> specification,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(SupportGrant supportGrant, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public void Replace(SupportGrant replacement) => _grant = replacement;
    }

    private sealed class PartnerRepository(PartnerAccount partner) : IPartnerAccountRepository
    {
        public Task AcquireCapacityLockAsync(Guid partnerAccountId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<PartnerAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<PartnerAccount?>(partner.Id == id ? partner : null);

        public Task<PartnerAccount?> GetActiveAsync(CancellationToken cancellationToken) =>
            Task.FromResult<PartnerAccount?>(partner);

        public Task AddAsync(PartnerAccount partnerAccount, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class CustomerRepository(CustomerAccount customer) : ICustomerAccountRepository
    {
        public Task<int> CountActiveAsync(Guid partnerAccountId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CustomerAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<CustomerAccount?>(customer.Id == id ? customer : null);

        public Task<PaginatedResult<CustomerAccount>> ListAsync(
            IQuerySpecification<CustomerAccount> specification,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(CustomerAccount customerAccount, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class ManagedInstanceRepository(ManagedEventInstance instance)
        : IManagedEventInstanceRepository
    {
        public Task<int> CountByCustomerAsync(Guid customerAccountId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ManagedEventInstance?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<ManagedEventInstance?>(instance.Id == id ? instance : null);

        public Task<ManagedEventInstance?> GetByDeploymentIdAsync(
            Guid deploymentId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ManagedEventInstance?> GetByPublicEndpointAsync(
            Uri publicEndpoint,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<PaginatedResult<ManagedEventInstance>> ListAsync(
            IQuerySpecification<ManagedEventInstance> specification,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(ManagedEventInstance instance, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class InfrastructureRepository : IInfrastructureConnectionRepository
    {
        public Task<InfrastructureConnection?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<PaginatedResult<InfrastructureConnection>> ListAsync(
            IQuerySpecification<InfrastructureConnection> specification,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(InfrastructureConnection connection, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class ProvisioningOperationRepository : IProvisioningOperationRepository
    {
        public Task<int> CountActiveAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<int> CountActiveByDeploymentAsync(Guid deploymentId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<int> GetMaximumActiveByDeploymentAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<PaginatedResult<ProvisioningOperation>> ListByCustomerAsync(
            Guid customerAccountId,
            PageRequest page,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ProvisioningOperation?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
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
            IQuerySpecification<ProvisioningOperation> specification,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(ProvisioningOperation operation, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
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

    private sealed class HumanActor : ICurrentActor
    {
        public bool IsAuthenticated => true;
        public CurrentActorKind Kind => CurrentActorKind.HumanOperator;
        public string? Subject => "operator-123";
        public Guid? PartnerAccountId => PartnerId;
        public IReadOnlySet<string> Roles { get; } = new HashSet<string>();
        public IReadOnlySet<string> Scopes { get; } = new HashSet<string>();
        public Guid? SupportGrantId => GrantId;
    }

    private sealed class RequestContext : IRequestContext
    {
        public string CorrelationId => "01982db0-c800-7000-8000-000000000005";
    }

    private sealed class UuidGenerator : IUuidGenerator
    {
        public Guid New() => Guid.Parse("01982db0-c800-7000-8000-000000000006");
    }

    private sealed class Clock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }
}
