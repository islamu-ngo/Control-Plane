// ABOUTME: Lists customers, Coolify connections, and Event deployments owned by the active partner.
// ABOUTME: Applies bounded specification paging and maps entities to stable secret-free views.

using System.Linq.Expressions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Customers;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Features.InfrastructureConnections;
using Event.ControlPlane.Application.Features.Partners;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Infrastructure;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.Fleet;

public sealed record ListCustomerAccountsQuery(
    int PageNumber = PageRequest.DefaultPageNumber,
    int PageSize = PageRequest.DefaultPageSize)
    : IRequest<CommandResult<CustomerAccountCollectionView>>, IAuthorizedRequest;

public sealed record CustomerAccountCollectionView(
    PaginatedResult<CustomerAccountView> Page,
    bool CanCreate);

public sealed record ListInfrastructureConnectionsQuery(
    int PageNumber = PageRequest.DefaultPageNumber,
    int PageSize = PageRequest.DefaultPageSize)
    : IRequest<CommandResult<PaginatedResult<InfrastructureConnectionView>>>, IAuthorizedRequest;

public sealed record ListEventDeploymentsQuery(
    int PageNumber = PageRequest.DefaultPageNumber,
    int PageSize = PageRequest.DefaultPageSize)
    : IRequest<CommandResult<PaginatedResult<EventDeploymentView>>>, IAuthorizedRequest;

public sealed class ListCustomerAccountsQueryHandler(
    IPartnerAccountRepository partnerAccounts,
    ICustomerAccountRepository customerAccounts,
    ControlPlaneCapacityPolicyService capacity)
    : IRequestHandler<ListCustomerAccountsQuery, CommandResult<CustomerAccountCollectionView>>
{
    public async Task<CommandResult<CustomerAccountCollectionView>> Handle(
        ListCustomerAccountsQuery request,
        CancellationToken cancellationToken)
    {
        await FleetPageValidator<ListCustomerAccountsQuery>.ValidateAsync(
            request,
            query => query.PageNumber,
            query => query.PageSize,
            cancellationToken);
        var partner = await partnerAccounts.GetActiveAsync(cancellationToken);
        if (partner is null)
        {
            return CommandResult<CustomerAccountCollectionView>.Failed(new ApplicationError(
                "partner_not_bootstrapped",
                ApplicationErrorCategory.NotFound,
                "This Control Plane does not have an active partner account."));
        }

        var page = await customerAccounts.ListAsync(
            PartnerFleetListSpecification.Customers(
                partner.Id,
                new PageRequest(request.PageNumber, request.PageSize)),
            cancellationToken);
        var capacityError = await capacity.CheckActiveCustomerCapacityAsync(
            partner,
            cancellationToken);
        return CommandResult<CustomerAccountCollectionView>.Succeeded(new(
            PartnerFleetListResult.Map(page, CustomerAccountView.From),
            capacityError is null));
    }
}

public sealed class ListInfrastructureConnectionsQueryHandler(
    IPartnerAccountRepository partnerAccounts,
    IInfrastructureConnectionRepository connections)
    : IRequestHandler<
        ListInfrastructureConnectionsQuery,
        CommandResult<PaginatedResult<InfrastructureConnectionView>>>
{
    public async Task<CommandResult<PaginatedResult<InfrastructureConnectionView>>> Handle(
        ListInfrastructureConnectionsQuery request,
        CancellationToken cancellationToken)
    {
        await FleetPageValidator<ListInfrastructureConnectionsQuery>.ValidateAsync(
            request,
            query => query.PageNumber,
            query => query.PageSize,
            cancellationToken);
        var partner = await partnerAccounts.GetActiveAsync(cancellationToken);
        if (partner is null)
        {
            return PartnerFleetListResult.MissingPartner<InfrastructureConnectionView>();
        }

        var page = await connections.ListAsync(
            PartnerFleetListSpecification.Connections(
                partner.Id,
                new PageRequest(request.PageNumber, request.PageSize)),
            cancellationToken);
        return CommandResult<PaginatedResult<InfrastructureConnectionView>>.Succeeded(
            PartnerFleetListResult.Map(page, InfrastructureConnectionView.From));
    }
}

public sealed class ListEventDeploymentsQueryHandler(
    IPartnerAccountRepository partnerAccounts,
    ICustomerAccountRepository customerAccounts,
    IInfrastructureConnectionRepository connections,
    IEventDeploymentRepository deployments)
    : IRequestHandler<ListEventDeploymentsQuery, CommandResult<PaginatedResult<EventDeploymentView>>>
{
    public async Task<CommandResult<PaginatedResult<EventDeploymentView>>> Handle(
        ListEventDeploymentsQuery request,
        CancellationToken cancellationToken)
    {
        await FleetPageValidator<ListEventDeploymentsQuery>.ValidateAsync(
            request,
            query => query.PageNumber,
            query => query.PageSize,
            cancellationToken);
        var partner = await partnerAccounts.GetActiveAsync(cancellationToken);
        if (partner is null)
        {
            return PartnerFleetListResult.MissingPartner<EventDeploymentView>();
        }

        var customerIds = await ListCustomerIdsAsync(partner.Id, cancellationToken);
        var connectionIds = await ListConnectionIdsAsync(partner.Id, cancellationToken);
        if (customerIds.Length == 0 || connectionIds.Length == 0)
        {
            return CommandResult<PaginatedResult<EventDeploymentView>>.Succeeded(
                new([], request.PageNumber, request.PageSize, 0));
        }

        var page = await deployments.ListAsync(
            PartnerFleetListSpecification.Deployments(
                customerIds,
                connectionIds,
                new PageRequest(request.PageNumber, request.PageSize)),
            cancellationToken);
        return CommandResult<PaginatedResult<EventDeploymentView>>.Succeeded(
            PartnerFleetListResult.Map(page, EventDeploymentView.From));
    }

    private async Task<Guid[]> ListCustomerIdsAsync(
        Guid partnerAccountId,
        CancellationToken cancellationToken)
    {
        var ids = new List<Guid>();
        var pageNumber = 1;
        while (true)
        {
            var page = await customerAccounts.ListAsync(
                PartnerFleetListSpecification.Customers(
                    partnerAccountId,
                    new PageRequest(pageNumber, PageRequest.MaximumPageSize),
                    orderByUpdatedAt: false),
                cancellationToken);
            ids.AddRange(page.Items.Select(customer => customer.Id));
            if (page.Items.Count == 0 || ids.Count >= page.TotalCount)
            {
                return [.. ids];
            }

            pageNumber++;
        }
    }

    private async Task<Guid[]> ListConnectionIdsAsync(
        Guid partnerAccountId,
        CancellationToken cancellationToken)
    {
        var ids = new List<Guid>();
        var pageNumber = 1;
        while (true)
        {
            var page = await connections.ListAsync(
                PartnerFleetListSpecification.Connections(
                    partnerAccountId,
                    new PageRequest(pageNumber, PageRequest.MaximumPageSize),
                    orderByUpdatedAt: false),
                cancellationToken);
            ids.AddRange(page.Items.Select(connection => connection.Id));
            if (page.Items.Count == 0 || ids.Count >= page.TotalCount)
            {
                return [.. ids];
            }

            pageNumber++;
        }
    }
}

internal static class PartnerFleetListSpecification
{
    public static QuerySpecification<CustomerAccount> Customers(
        Guid partnerAccountId,
        PageRequest page,
        bool orderByUpdatedAt = true) =>
        new(
            customer => customer.PartnerAccountId == partnerAccountId,
            orderByUpdatedAt
                ? [new(customer => customer.UpdatedAt, Descending: true), new(customer => customer.Id)]
                : [new(customer => customer.Id)],
            page);

    public static QuerySpecification<InfrastructureConnection> Connections(
        Guid partnerAccountId,
        PageRequest page,
        bool orderByUpdatedAt = true) =>
        new(
            connection => connection.PartnerAccountId == partnerAccountId,
            orderByUpdatedAt
                ? [new(connection => connection.UpdatedAt, Descending: true), new(connection => connection.Id)]
                : [new(connection => connection.Id)],
            page);

    public static QuerySpecification<EventDeployment> Deployments(
        Guid[] customerIds,
        Guid[] connectionIds,
        PageRequest page) =>
        new(
            deployment => customerIds.Contains(deployment.CustomerAccountId)
                && connectionIds.Contains(deployment.InfrastructureConnectionId),
            [new(deployment => deployment.UpdatedAt, Descending: true), new(deployment => deployment.Id)],
            page);
}

internal static class PartnerFleetListResult
{
    public static CommandResult<PaginatedResult<TView>> MissingPartner<TView>() =>
        CommandResult<PaginatedResult<TView>>.Failed(new ApplicationError(
            "partner_not_bootstrapped",
            ApplicationErrorCategory.NotFound,
            "This Control Plane does not have an active partner account."));

    public static PaginatedResult<TView> Map<TEntity, TView>(
        PaginatedResult<TEntity> page,
        Func<TEntity, TView> map) =>
        new(
            [.. page.Items.Select(map)],
            page.PageNumber,
            page.PageSize,
            page.TotalCount);
}

internal sealed class FleetPageValidator<TRequest> : AbstractValidator<TRequest>
{
    private FleetPageValidator(
        Expression<Func<TRequest, int>> pageNumber,
        Expression<Func<TRequest, int>> pageSize)
    {
        RuleFor(pageNumber).GreaterThanOrEqualTo(1);
        RuleFor(pageSize).InclusiveBetween(1, PageRequest.MaximumPageSize);
    }

    public static Task ValidateAsync(
        TRequest request,
        Expression<Func<TRequest, int>> pageNumber,
        Expression<Func<TRequest, int>> pageSize,
        CancellationToken cancellationToken) =>
        new FleetPageValidator<TRequest>(pageNumber, pageSize)
            .ValidateAndThrowAsync(request, cancellationToken);
}
