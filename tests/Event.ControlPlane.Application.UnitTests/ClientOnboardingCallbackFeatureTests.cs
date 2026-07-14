// ABOUTME: Verifies callback subscription ownership, one-time secret responses, replay, and rotation audit.
// ABOUTME: Uses hash-only secret test storage so no fake persistence path retains returned plaintext.

using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Onboarding;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Messaging;
using Event.ControlPlane.Domain.Onboarding;
using Microsoft.Extensions.Logging.Abstractions;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class ClientOnboardingCallbackFeatureTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 7, 12, 17, 0, 0, TimeSpan.Zero);
    private static readonly Guid PartnerId = Id(1);
    private static readonly Guid CustomerId = Id(2);

    [Test]
    public async Task CreateAndRotate_ReturnSecretOnceAndHideForeignCustomer()
    {
        var fixture = Fixture();
        var create = new CreateCallbackSubscriptionCommand(
            CustomerId,
            new Uri("https://8.8.8.8/callback"),
            "callback-create-1");

        var first = await fixture.Handler.Handle(create, CancellationToken.None);
        var replay = await fixture.Handler.Handle(create, CancellationToken.None);

        await Assert.That(first.IsSuccess).IsTrue();
        await Assert.That(first.Value!.SecretReturned).IsTrue();
        await Assert.That(first.Value.SigningSecret).IsNotNull();
        await Assert.That(replay.IsSuccess).IsTrue();
        await Assert.That(replay.Value!.SecretReturned).IsFalse();
        await Assert.That(replay.Value.SigningSecret).IsNull();
        await Assert.That(fixture.Subscriptions.Items.Count).IsEqualTo(1);
        await Assert.That(fixture.Secrets.Hashes.Count).IsEqualTo(1);
        await Assert.That(fixture.Idempotency.Records.Single().Result)
            .DoesNotContain(first.Value.SigningSecret!);

        var subscriptionId = first.Value.Subscription.Id;
        var rotate = new RotateCallbackSubscriptionCommand(subscriptionId, "callback-rotate-1");
        var rotated = await fixture.Handler.Handle(rotate, CancellationToken.None);
        var rotateReplay = await fixture.Handler.Handle(rotate, CancellationToken.None);

        await Assert.That(rotated.IsSuccess).IsTrue();
        await Assert.That(rotated.Value!.SecretReturned).IsTrue();
        await Assert.That(rotated.Value.SigningSecret).IsNotNull();
        await Assert.That(rotateReplay.IsSuccess).IsTrue();
        await Assert.That(rotateReplay.Value!.SecretReturned).IsFalse();
        await Assert.That(rotateReplay.Value.SigningSecret).IsNull();
        await Assert.That(rotated.Value.Subscription.SigningKeyVersion).IsEqualTo(2);
        await Assert.That(fixture.Secrets.Hashes.Count).IsEqualTo(1);
        await Assert.That(fixture.Audits.Entries.Select(entry => entry.Action))
            .Contains("callback-subscription.created");
        await Assert.That(fixture.Audits.Entries.Select(entry => entry.Action))
            .Contains("callback-subscription.rotated");

        var foreign = await fixture.Handler.Handle(
            new CreateCallbackSubscriptionCommand(
                Id(99),
                new Uri("https://8.8.4.4/callback"),
                "callback-create-foreign"),
            CancellationToken.None);
        await Assert.That(foreign.IsSuccess).IsFalse();
        await Assert.That(foreign.Error!.Code).IsEqualTo("customer_not_found");
        await Assert.That(fixture.Subscriptions.Items.Count).IsEqualTo(1);
    }

    [Test]
    public async Task ReplaysPrecedeMutableEndpointAndSubscriptionStateButKeepHashConflicts()
    {
        var fixture = Fixture();
        var create = new CreateCallbackSubscriptionCommand(
            CustomerId,
            new Uri("https://8.8.8.8/callback"),
            "callback-create-replay");
        var created = await fixture.Handler.Handle(create, CancellationToken.None);
        fixture.EndpointPolicy.Allowed = false;

        var replay = await fixture.Handler.Handle(create, CancellationToken.None);
        var conflict = await fixture.Handler.Handle(
            create with { Endpoint = new Uri("https://8.8.4.4/callback") },
            CancellationToken.None);

        await Assert.That(replay.IsSuccess).IsTrue();
        await Assert.That(replay.Value!.SecretReturned).IsFalse();
        await Assert.That(conflict.IsSuccess).IsFalse();
        await Assert.That(conflict.Error!.Code).IsEqualTo("idempotency_key_conflict");

        var rotate = new RotateCallbackSubscriptionCommand(
            created.Value!.Subscription.Id,
            "callback-rotate-replay");
        var rotated = await fixture.Handler.Handle(rotate, CancellationToken.None);
        fixture.Subscriptions.Items.Single().Revoke(Now.AddMinutes(1));
        var rotateReplay = await fixture.Handler.Handle(rotate, CancellationToken.None);

        await Assert.That(rotated.IsSuccess).IsTrue();
        await Assert.That(rotateReplay.IsSuccess).IsTrue();
        await Assert.That(rotateReplay.Value!.SecretReturned).IsFalse();
    }

    [Test]
    public async Task FailedCreateReplayPreservesOriginalProblemWithoutRepeatingMutableChecks()
    {
        var fixture = Fixture();
        fixture.EndpointPolicy.Allowed = false;
        var endpointRequest = new CreateCallbackSubscriptionCommand(
            CustomerId,
            new Uri("https://8.8.8.8/callback"),
            "callback-create-invalid-endpoint");

        var endpointFailure = await fixture.Handler.Handle(endpointRequest, CancellationToken.None);
        fixture.EndpointPolicy.Allowed = true;
        var endpointReplay = await fixture.Handler.Handle(endpointRequest, CancellationToken.None);
        var hashConflict = await fixture.Handler.Handle(
            endpointRequest with { Endpoint = new Uri("https://8.8.4.4/callback") },
            CancellationToken.None);

        await AssertSameErrorAsync(endpointFailure, endpointReplay);
        await Assert.That(endpointFailure.Error!.Category)
            .IsEqualTo(ApplicationErrorCategory.Validation);
        await Assert.That(fixture.EndpointPolicy.CallCount).IsEqualTo(1);
        await Assert.That(fixture.Idempotency.Records.Single(record =>
                record.Key == endpointRequest.IdempotencyKey).ResultStatusCode)
            .IsEqualTo(400);
        await Assert.That(hashConflict.Error!.Code).IsEqualTo("idempotency_key_conflict");

        fixture.Customer.SetStatus(AccountStatus.Inactive, Now.AddMinutes(1));
        var inactiveRequest = endpointRequest with
        {
            IdempotencyKey = "callback-create-inactive-customer"
        };
        var inactiveFailure = await fixture.Handler.Handle(inactiveRequest, CancellationToken.None);
        fixture.Customer.SetStatus(AccountStatus.Active, Now.AddMinutes(2));
        var inactiveReplay = await fixture.Handler.Handle(inactiveRequest, CancellationToken.None);

        await AssertSameErrorAsync(inactiveFailure, inactiveReplay);
        await Assert.That(inactiveFailure.Error!.Category)
            .IsEqualTo(ApplicationErrorCategory.NotFound);
        await Assert.That(fixture.EndpointPolicy.CallCount).IsEqualTo(2);
        await Assert.That(fixture.Idempotency.Records.Single(record =>
                record.Key == inactiveRequest.IdempotencyKey).ResultStatusCode)
            .IsEqualTo(404);
        await Assert.That(fixture.Subscriptions.Items).IsEmpty();
    }

    private static async Task AssertSameErrorAsync(
        CommandResult<CallbackSubscriptionWriteView> expected,
        CommandResult<CallbackSubscriptionWriteView> actual)
    {
        await Assert.That(expected.IsSuccess).IsFalse();
        await Assert.That(actual.IsSuccess).IsFalse();
        await Assert.That(actual.Error!.Code).IsEqualTo(expected.Error!.Code);
        await Assert.That(actual.Error.Category).IsEqualTo(expected.Error.Category);
        await Assert.That(actual.Error.RedactedMessage).IsEqualTo(expected.Error.RedactedMessage);
    }

    private static TestFixture Fixture()
    {
        var partner = PartnerAccount.Create(PartnerId, "Partner", Now);
        var customer = CustomerAccount.Create(
            CustomerId,
            PartnerId,
            "Customer",
            "customer-1",
            null,
            Now);
        var foreign = CustomerAccount.Create(
            Id(99),
            Id(98),
            "Foreign",
            "foreign-1",
            null,
            Now);
        var subscriptions = new SubscriptionRepository();
        var secrets = new HashOnlySecretStore();
        var idempotencyRepository = new IdempotencyRepository();
        var audits = new AuditWriter();
        var clock = new FixedClock(Now);
        var endpointPolicy = new MutableEndpointPolicy();
        var handler = new ClientOnboardingCallbackHandler(
            new PartnerRepository(partner),
            new CustomerRepository(customer, foreign),
            new OnboardingOrderRepository(),
            subscriptions,
            new DeliveryRepository(),
            secrets,
            endpointPolicy,
            new IdempotencyService(idempotencyRepository, clock, new UuidGenerator()),
            new ImmediateUnitOfWork(),
            audits,
            new MachineActor(),
            new FixedRequestContext(),
            new UuidGenerator(),
            clock,
            NullLogger<ClientOnboardingCallbackHandler>.Instance);
        return new(
            handler,
            subscriptions,
            secrets,
            idempotencyRepository,
            audits,
            endpointPolicy,
            customer);
    }

    private static Guid Id(int suffix) =>
        Guid.Parse($"01981113-0000-7000-8000-{suffix:D12}");

    private sealed record TestFixture(
        ClientOnboardingCallbackHandler Handler,
        SubscriptionRepository Subscriptions,
        HashOnlySecretStore Secrets,
        IdempotencyRepository Idempotency,
        AuditWriter Audits,
        MutableEndpointPolicy EndpointPolicy,
        CustomerAccount Customer);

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

    private sealed class CustomerRepository(params CustomerAccount[] customers)
        : ICustomerAccountRepository
    {
        public Task<int> CountActiveAsync(
            Guid partnerAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(customers.Count(customer =>
                customer.PartnerAccountId == partnerAccountId
                && customer.Status == AccountStatus.Active));

        public Task<CustomerAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(customers.SingleOrDefault(customer => customer.Id == id));

        public Task<PaginatedResult<CustomerAccount>> ListAsync(
            IQuerySpecification<CustomerAccount> specification,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task AddAsync(CustomerAccount customerAccount, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class OnboardingOrderRepository : IClientOnboardingOrderRepository
    {
        public Task<int> CountActiveByCustomerAsync(
            Guid partnerAccountId,
            Guid customerAccountId,
            CancellationToken cancellationToken) =>
            Task.FromResult(0);

        public Task<ClientOnboardingOrder?> GetAsync(
            Guid partnerAccountId,
            Guid orderId,
            CancellationToken cancellationToken) =>
            Task.FromResult<ClientOnboardingOrder?>(null);

        public Task<ClientOnboardingOrder?> GetByExternalReferenceAsync(
            Guid partnerAccountId,
            string externalSource,
            string externalReference,
            CancellationToken cancellationToken) =>
            Task.FromResult<ClientOnboardingOrder?>(null);

        public Task<ClientOnboardingOrder?> GetByOperationIdAsync(
            Guid operationId,
            CancellationToken cancellationToken) =>
            Task.FromResult<ClientOnboardingOrder?>(null);

        public Task<IReadOnlyList<ClientOnboardingOrder>> ListByCustomerAsync(
            Guid partnerAccountId,
            Guid customerAccountId,
            int maximumCount,
            CancellationToken cancellationToken)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumCount);
            return Task.FromResult<IReadOnlyList<ClientOnboardingOrder>>([]);
        }

        public Task<bool> TryAddAsync(
            ClientOnboardingOrder order,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class SubscriptionRepository : ICallbackSubscriptionRepository
    {
        public List<CallbackSubscription> Items { get; } = [];

        public Task<CallbackSubscription?> GetAsync(
            Guid partnerAccountId,
            Guid subscriptionId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Items.SingleOrDefault(item =>
                item.PartnerAccountId == partnerAccountId && item.Id == subscriptionId));

        public Task<IReadOnlyList<CallbackSubscription>> ListAsync(
            Guid partnerAccountId,
            Guid customerAccountId,
            int maximumCount,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<CallbackSubscription>>(Items
                .Where(item => item.PartnerAccountId == partnerAccountId
                    && item.CustomerAccountId == customerAccountId)
                .Take(maximumCount)
                .ToArray());

        public Task AddAsync(
            CallbackSubscription subscription,
            CancellationToken cancellationToken)
        {
            Items.Add(subscription);
            return Task.CompletedTask;
        }
    }

    private sealed class DeliveryRepository : IClientOnboardingCallbackDeliveryRepository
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
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class HashOnlySecretStore : ICallbackSigningSecretStore
    {
        public Dictionary<string, string> Hashes { get; } = new(StringComparer.Ordinal);

        public Task<CallbackSigningSecretReference> StoreAsync(
            ReadOnlyMemory<char> secret,
            CancellationToken cancellationToken)
        {
            var reference = $"callback:{Guid.CreateVersion7():N}";
            Hashes[reference] = Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(secret.ToString()))).ToLowerInvariant();
            return Task.FromResult(new CallbackSigningSecretReference(reference));
        }

        public Task<TResult> UseAsync<TResult>(
            CallbackSigningSecretReference reference,
            UseCredentialAsync<TResult> useSecret,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task RevokeAsync(
            CallbackSigningSecretReference reference,
            CancellationToken cancellationToken)
        {
            Hashes.Remove(reference.Value);
            return Task.CompletedTask;
        }
    }

    private sealed class IdempotencyRepository : IIdempotencyRepository
    {
        public List<IdempotencyRecord> Records { get; } = [];

        public Task<IdempotencyRecord?> GetAsync(
            string route,
            string actorId,
            string key,
            CancellationToken cancellationToken) =>
            Task.FromResult(Records.SingleOrDefault(record =>
                record.Route == route && record.ActorId == actorId && record.Key == key));

        public Task<bool> TryAddAsync(IdempotencyRecord record, CancellationToken cancellationToken)
        {
            Records.Add(record);
            return Task.FromResult(true);
        }

        public Task<bool> CompleteAsync(
            Guid id,
            int statusCode,
            string? result,
            DateTimeOffset completedAt,
            CancellationToken cancellationToken) =>
            Apply(id, record => record.Complete(statusCode, result, completedAt));

        public Task<bool> FailAsync(
            Guid id,
            int statusCode,
            string? result,
            DateTimeOffset completedAt,
            CancellationToken cancellationToken) =>
            Apply(id, record => record.Fail(statusCode, result, completedAt));

        private Task<bool> Apply(Guid id, Action<IdempotencyRecord> action)
        {
            var record = Records.SingleOrDefault(item => item.Id == id);
            if (record is null)
            {
                return Task.FromResult(false);
            }

            action(record);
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

    private sealed class MutableEndpointPolicy : ICallbackEndpointPolicy
    {
        public bool Allowed { get; set; } = true;
        public int CallCount { get; private set; }

        public Task<bool> IsAllowedAsync(Uri endpoint, CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(Allowed);
        }
    }

    private sealed class ImmediateUnitOfWork : IUnitOfWork
    {
        public Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken) => operation(cancellationToken);

        public Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken) => operation(cancellationToken);
    }

    private sealed class MachineActor : ICurrentActor
    {
        public bool IsAuthenticated => true;
        public CurrentActorKind Kind => CurrentActorKind.PartnerMachine;
        public string? Subject => "partner-machine";
        public Guid? PartnerAccountId => PartnerId;
        public IReadOnlySet<string> Roles { get; } = new HashSet<string>();
        public IReadOnlySet<string> Scopes { get; } = new HashSet<string>();
        public Guid? SupportGrantId => null;
    }

    private sealed class FixedRequestContext : IRequestContext
    {
        public string CorrelationId => "correlation-001";
    }

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }

    private sealed class UuidGenerator : IUuidGenerator
    {
        public Guid New() => Guid.CreateVersion7();
    }
}
