// ABOUTME: Verifies customer reads cannot cross the active partner ownership boundary.
// ABOUTME: Uses in-memory repository ports to keep the security check isolated from PostgreSQL.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Customers;
using Event.ControlPlane.Application.Features.Fleet;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class CustomerAccountFeatureTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 7, 11, 21, 0, 0, TimeSpan.Zero);
    private static readonly Guid ActivePartnerId =
        Guid.Parse("01980b17-fc00-7000-8000-000000000001");
    private static readonly Guid OtherPartnerId =
        Guid.Parse("01980b17-fc00-7000-8000-000000000002");
    private static readonly Guid CustomerId =
        Guid.Parse("01980b17-fc00-7000-8000-000000000003");

    [Test]
    public async Task GetCustomerAccount_HidesAccountsOwnedByAnotherPartner()
    {
        var activePartner = PartnerAccount.Create(ActivePartnerId, "Active Partner", Now);
        var otherCustomer = CustomerAccount.Create(
            CustomerId,
            OtherPartnerId,
            "Other Customer",
            null,
            null,
            Now);
        var handler = new GetCustomerAccountQueryHandler(
            new StubPartnerRepository(activePartner),
            new StubCustomerRepository(otherCustomer));

        var result = await handler.Handle(
            new GetCustomerAccountQuery(CustomerId),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error!.Code).IsEqualTo("customer_not_found");
    }

    [Test]
    public async Task ListCustomerAccounts_ReturnsOnlyActivePartnerAccounts()
    {
        var activePartner = PartnerAccount.Create(ActivePartnerId, "Active Partner", Now);
        var ownedCustomer = CustomerAccount.Create(
            CustomerId,
            ActivePartnerId,
            "Owned Customer",
            null,
            null,
            Now);
        var otherCustomer = CustomerAccount.Create(
            Guid.Parse("01980b17-fc00-7000-8000-000000000004"),
            OtherPartnerId,
            "Other Customer",
            null,
            null,
            Now);
        var partners = new StubPartnerRepository(activePartner);
        var customers = new StubCustomerRepository(ownedCustomer, otherCustomer);
        var handler = new ListCustomerAccountsQueryHandler(
            partners,
            customers,
            CapacityPolicyTestFixtures.Create(partners, customers));

        var result = await handler.Handle(
            new ListCustomerAccountsQuery(),
            CancellationToken.None);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value!.Page.Items).HasSingleItem();
        await Assert.That(result.Value.Page.Items[0].Id).IsEqualTo(CustomerId);
    }

    private sealed class StubPartnerRepository(PartnerAccount activePartner)
        : IPartnerAccountRepository
    {
        public Task AcquireCapacityLockAsync(
            Guid partnerAccountId,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }

        public Task<PartnerAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(activePartner.Id == id ? activePartner : null);

        public Task<PartnerAccount?> GetActiveAsync(CancellationToken cancellationToken) =>
            Task.FromResult<PartnerAccount?>(activePartner);

        public Task AddAsync(PartnerAccount partnerAccount, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class StubCustomerRepository(params CustomerAccount[] customers)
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
            CancellationToken cancellationToken)
        {
            var page = specification.Page ?? new PageRequest();
            var matches = specification.Criteria is null
                ? customers
                : customers.Where(specification.Criteria.Compile()).ToArray();
            return Task.FromResult(new PaginatedResult<CustomerAccount>(
                matches.Skip(page.Offset).Take(page.PageSize).ToArray(),
                page.PageNumber,
                page.PageSize,
                matches.LongLength));
        }

        public Task AddAsync(CustomerAccount customerAccount, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
