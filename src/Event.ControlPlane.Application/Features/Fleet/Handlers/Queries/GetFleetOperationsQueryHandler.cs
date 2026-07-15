// ABOUTME: Builds a bounded one-partner fleet projection with closed operational filters and summaries.
// ABOUTME: Joins only local hosting status evidence and never loads Event tenant or business payloads.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Observability;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.Fleet;

public sealed class GetFleetOperationsQueryHandler(
    IPartnerAccountRepository partners,
    ICustomerAccountRepository customers,
    IManagedEventInstanceRepository managedInstances,
    IInstanceSnapshotRepository snapshots,
    IProviderReconciliationSnapshotRepository providerReconciliations,
    IIncidentRepository incidents,
    IClock clock)
    : IRequestHandler<GetFleetOperationsQuery, CommandResult<FleetOperationsView>>
{
    private const int MaximumCandidateInstances = 500;

    public async Task<CommandResult<FleetOperationsView>> Handle(
        GetFleetOperationsQuery request,
        CancellationToken cancellationToken)
    {
        await new GetFleetOperationsQueryValidator().ValidateAndThrowAsync(request, cancellationToken);
        var partner = await partners.GetActiveAsync(cancellationToken);
        if (partner is null)
        {
            return CommandResult<FleetOperationsView>.Failed(new ApplicationError(
                "partner_not_bootstrapped",
                ApplicationErrorCategory.NotFound,
                "This Control Plane does not have an active partner account."));
        }

        var customerMap = await LoadCustomersAsync(partner.Id, cancellationToken);
        if (request.CustomerAccountId is { } requestedCustomerId
            && !customerMap.ContainsKey(requestedCustomerId))
        {
            return CommandResult<FleetOperationsView>.Failed(new ApplicationError(
                "customer_not_found",
                ApplicationErrorCategory.NotFound,
                "The customer account was not found."));
        }

        var customerIds = request.CustomerAccountId is { } customerId
            ? new[] { customerId }
            : customerMap.Keys.ToArray();
        var candidates = await LoadCandidateInstancesAsync(request, customerIds, cancellationToken);
        var candidateIds = candidates.Items.Select(instance => instance.Id).ToArray();
        var unresolvedIncidents = await incidents.CountUnresolvedByManagedInstancesAsync(
            partner.Id,
            candidateIds,
            cancellationToken);
        var now = clock.UtcNow;
        var values = new List<FleetInstanceView>(candidates.Items.Count);
        foreach (var instance in candidates.Items)
        {
            var snapshot = await snapshots.GetLatestAsync(instance.Id, cancellationToken);
            var provider = await providerReconciliations.GetLatestAsync(instance.Id, cancellationToken);
            var freshness = snapshot is null
                ? FleetFreshnessState.Unknown
                : snapshot.ObservedAt <= now
                    && snapshot.IsFreshAt(now, TimeSpan.FromMinutes(5))
                    ? FleetFreshnessState.Fresh
                    : FleetFreshnessState.Stale;
            var providerState = provider is null
                ? FleetProviderState.Unknown
                : provider.IsIndeterminate
                    ? FleetProviderState.Indeterminate
                    : provider.IsDrifted ? FleetProviderState.Drifted : FleetProviderState.Matched;
            var incidentCount = unresolvedIncidents.GetValueOrDefault(instance.Id);
            var value = new FleetInstanceView(
                instance.Id,
                instance.CustomerAccountId,
                customerMap[instance.CustomerAccountId].DisplayName,
                customerMap[instance.CustomerAccountId].Status,
                instance.DeploymentId,
                instance.DisplayName,
                instance.EventDeploymentMode,
                instance.Environment,
                instance.RegistrationState,
                instance.TrustState,
                instance.CompatibilityState,
                snapshot?.HealthState ?? InstanceHealthState.Unknown,
                providerState,
                freshness,
                incidentCount,
                snapshot?.ObservedAt,
                instance.UpdatedAt);
            if ((request.HealthState is null || value.HealthState == request.HealthState)
                && (request.ProviderState is null || value.ProviderState == request.ProviderState)
                && (request.FreshnessState is null || value.FreshnessState == request.FreshnessState)
                && (request.HasOpenIncident is null
                    || (value.OpenIncidentCount > 0) == request.HasOpenIncident))
            {
                values.Add(value);
            }
        }

        var ordered = request.Sort switch
        {
            FleetSort.NameAscending => values.OrderBy(value => value.DisplayName, StringComparer.Ordinal)
                .ThenBy(value => value.Id),
            FleetSort.HealthAscending => values.OrderBy(value => value.HealthState)
                .ThenBy(value => value.DisplayName, StringComparer.Ordinal)
                .ThenBy(value => value.Id),
            _ => values.OrderByDescending(value => value.UpdatedAt).ThenBy(value => value.Id)
        };
        var totalCount = values.Count;
        var items = ordered
            .Skip((request.PageNumber - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToArray();
        return CommandResult<FleetOperationsView>.Succeeded(new(
            items,
            new FleetSummaryView(
                totalCount,
                values.Count(value => value.HealthState == InstanceHealthState.Healthy),
                values.Count(value => value.HealthState == InstanceHealthState.Degraded),
                values.Count(value => value.HealthState == InstanceHealthState.Unavailable),
                values.Count(value => value.HealthState == InstanceHealthState.Unknown),
                values.Count(value => value.ProviderState == FleetProviderState.Drifted),
                values.Count(value => value.ProviderState == FleetProviderState.Indeterminate),
                values.Count(value => value.FreshnessState == FleetFreshnessState.Stale),
                values.Count(value => value.OpenIncidentCount > 0)),
            request.PageNumber,
            request.PageSize,
            totalCount,
            (long)Math.Ceiling(totalCount / (double)request.PageSize),
            candidates.TotalCount > MaximumCandidateInstances));
    }

    private async Task<Dictionary<Guid, CustomerAccount>> LoadCustomersAsync(
        Guid partnerAccountId,
        CancellationToken cancellationToken)
    {
        var values = new Dictionary<Guid, CustomerAccount>();
        for (var pageNumber = 1; ; pageNumber++)
        {
            var page = await customers.ListAsync(
                new QuerySpecification<CustomerAccount>(
                    customer => customer.PartnerAccountId == partnerAccountId,
                    [new(customer => customer.Id)],
                    new PageRequest(pageNumber, PageRequest.MaximumPageSize)),
                cancellationToken);
            foreach (var customer in page.Items)
            {
                values.Add(customer.Id, customer);
            }

            if (page.Items.Count == 0 || values.Count >= page.TotalCount)
            {
                return values;
            }
        }
    }

    private async Task<CandidateInstances> LoadCandidateInstancesAsync(
        GetFleetOperationsQuery request,
        Guid[] customerIds,
        CancellationToken cancellationToken)
    {
        var values = new List<ManagedEventInstance>();
        long totalCount = 0;
        for (var pageNumber = 1; values.Count < MaximumCandidateInstances; pageNumber++)
        {
            var page = await managedInstances.ListAsync(
                new QuerySpecification<ManagedEventInstance>(
                    instance => customerIds.Contains(instance.CustomerAccountId)
                        && (request.RegistrationState == null
                            || instance.RegistrationState == request.RegistrationState)
                        && (request.EventDeploymentMode == null
                            || instance.EventDeploymentMode == request.EventDeploymentMode),
                    [new(instance => instance.UpdatedAt, Descending: true), new(instance => instance.Id)],
                    new PageRequest(pageNumber, PageRequest.MaximumPageSize)),
                cancellationToken);
            totalCount = page.TotalCount;
            values.AddRange(page.Items);
            if (page.Items.Count == 0 || values.Count >= page.TotalCount)
            {
                break;
            }
        }

        return new(values.Take(MaximumCandidateInstances).ToArray(), totalCount);
    }

    private sealed record CandidateInstances(
        IReadOnlyList<ManagedEventInstance> Items,
        long TotalCount);
}
