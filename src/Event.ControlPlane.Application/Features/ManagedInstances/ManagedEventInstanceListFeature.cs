// ABOUTME: Lists managed Event instances through the active partner's customer ownership boundary.
// ABOUTME: Returns compact lifecycle summaries for dashboard routing without provider or Event business payloads.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.ManagedInstances;

public sealed record ManagedEventInstanceSummaryView(
    Guid Id,
    Guid CustomerAccountId,
    string DisplayName,
    EventDeploymentMode EventDeploymentMode,
    ManagedEventEnvironment Environment,
    ManagedEventInstanceOrigin Origin,
    Uri PublicEndpoint,
    string? EventVersion,
    InstanceRegistrationState RegistrationState,
    InstanceTrustState TrustState,
    InstanceCompatibilityState CompatibilityState,
    DateTimeOffset UpdatedAt)
{
    internal static ManagedEventInstanceSummaryView From(ManagedEventInstance instance) =>
        new(
            instance.Id,
            instance.CustomerAccountId,
            instance.DisplayName,
            instance.EventDeploymentMode,
            instance.Environment,
            instance.Origin,
            instance.PublicEndpoint,
            instance.EventVersion,
            instance.RegistrationState,
            instance.TrustState,
            instance.CompatibilityState,
            instance.UpdatedAt);
}

public sealed record ListManagedEventInstancesQuery(
    int PageNumber = PageRequest.DefaultPageNumber,
    int PageSize = PageRequest.DefaultPageSize)
    : IRequest<CommandResult<PaginatedResult<ManagedEventInstanceSummaryView>>>, IAuthorizedRequest;

public sealed class ListManagedEventInstancesQueryHandler(
    IPartnerAccountRepository partnerAccounts,
    ICustomerAccountRepository customerAccounts,
    IManagedEventInstanceRepository managedInstances)
    : IRequestHandler<
        ListManagedEventInstancesQuery,
        CommandResult<PaginatedResult<ManagedEventInstanceSummaryView>>>
{
    public async Task<CommandResult<PaginatedResult<ManagedEventInstanceSummaryView>>> Handle(
        ListManagedEventInstancesQuery request,
        CancellationToken cancellationToken)
    {
        await new ListManagedEventInstancesQueryValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var partner = await partnerAccounts.GetActiveAsync(cancellationToken);
        if (partner is null)
        {
            return CommandResult<PaginatedResult<ManagedEventInstanceSummaryView>>.Failed(
                new ApplicationError(
                    "partner_not_bootstrapped",
                    ApplicationErrorCategory.NotFound,
                    "This Control Plane does not have an active partner account."));
        }

        var customerIds = await ListCustomerIdsAsync(partner.Id, cancellationToken);
        if (customerIds.Count == 0)
        {
            return CommandResult<PaginatedResult<ManagedEventInstanceSummaryView>>.Succeeded(
                new([], request.PageNumber, request.PageSize, 0));
        }

        var page = await managedInstances.ListAsync(
            new QuerySpecification<ManagedEventInstance>(
                instance => customerIds.Contains(instance.CustomerAccountId),
                [new(instance => instance.UpdatedAt, Descending: true), new(instance => instance.Id)],
                new PageRequest(request.PageNumber, request.PageSize)),
            cancellationToken);
        return CommandResult<PaginatedResult<ManagedEventInstanceSummaryView>>.Succeeded(
            new(
                page.Items.Select(ManagedEventInstanceSummaryView.From).ToArray(),
                page.PageNumber,
                page.PageSize,
                page.TotalCount));
    }

    private async Task<HashSet<Guid>> ListCustomerIdsAsync(
        Guid partnerAccountId,
        CancellationToken cancellationToken)
    {
        var ids = new HashSet<Guid>();
        var pageNumber = PageRequest.DefaultPageNumber;
        while (true)
        {
            var page = await customerAccounts.ListAsync(
                new QuerySpecification<CustomerAccount>(
                    customer => customer.PartnerAccountId == partnerAccountId,
                    [new(customer => customer.Id)],
                    new PageRequest(pageNumber, PageRequest.MaximumPageSize)),
                cancellationToken);
            ids.UnionWith(page.Items.Select(customer => customer.Id));
            if (page.Items.Count == 0 || ids.Count >= page.TotalCount)
            {
                return ids;
            }

            pageNumber++;
        }
    }
}

internal sealed class ListManagedEventInstancesQueryValidator
    : AbstractValidator<ListManagedEventInstancesQuery>
{
    public ListManagedEventInstancesQueryValidator()
    {
        RuleFor(request => request.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(request => request.PageSize).InclusiveBetween(1, PageRequest.MaximumPageSize);
    }
}
