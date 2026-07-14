// ABOUTME: Projects bounded customer-attributed deployments, instances, operations, incidents, and support evidence.
// ABOUTME: Excludes Event tenant administration, provider bodies, billing, pricing, and settlement data.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Observability;
using Event.ControlPlane.Domain.Operations;
using Event.ControlPlane.Domain.Support;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.Customers;

public sealed record GetCustomerOperationsSummaryQuery(Guid CustomerAccountId)
    : IRequest<CommandResult<CustomerOperationsSummaryView>>, IAuthorizedRequest;

public sealed record CustomerDeploymentSummaryView(
    Guid Id,
    string DisplayName,
    EventDeploymentStatus Status,
    EventDeploymentMode EventDeploymentMode,
    DateTimeOffset UpdatedAt);

public sealed record CustomerManagedInstanceSummaryView(
    Guid Id,
    Guid? DeploymentId,
    string DisplayName,
    EventDeploymentMode EventDeploymentMode,
    InstanceRegistrationState RegistrationState,
    InstanceTrustState TrustState,
    InstanceCompatibilityState CompatibilityState,
    InstanceHealthState HealthState,
    string ProviderState,
    DateTimeOffset? ObservedAt,
    bool IsFresh,
    DateTimeOffset UpdatedAt);

public sealed record CustomerOperationSummaryView(
    Guid Id,
    ProvisioningOperationKind Kind,
    ProvisioningOperationStatus Status,
    Guid? DeploymentId,
    Guid? ManagedEventInstanceId,
    Guid? ClientOnboardingOrderId,
    string CurrentStep,
    string? TerminalErrorCode,
    DateTimeOffset UpdatedAt);

public sealed record CustomerIncidentSummaryView(
    Guid Id,
    Guid ManagedEventInstanceId,
    Guid? DeploymentId,
    string Code,
    IncidentSeverity Severity,
    IncidentStatus Status,
    DateTimeOffset UpdatedAt);

public sealed record CustomerSupportSummaryView(
    Guid Id,
    Guid ManagedEventInstanceId,
    SupportAccessMode AccessMode,
    SupportGrantStatus Status,
    DateTimeOffset ExpiresAt);

public sealed record CustomerOperationsSummaryView(
    CustomerAccountView Customer,
    long DeploymentCount,
    long ManagedInstanceCount,
    long OperationCount,
    long IncidentCount,
    long SupportGrantCount,
    IReadOnlyList<CustomerDeploymentSummaryView> Deployments,
    IReadOnlyList<CustomerManagedInstanceSummaryView> ManagedInstances,
    IReadOnlyList<CustomerOperationSummaryView> Operations,
    IReadOnlyList<CustomerIncidentSummaryView> Incidents,
    IReadOnlyList<CustomerSupportSummaryView> SupportGrants);

public sealed class GetCustomerOperationsSummaryQueryHandler(
    IPartnerAccountRepository partners,
    ICustomerAccountRepository customers,
    IEventDeploymentRepository deployments,
    IManagedEventInstanceRepository managedInstances,
    IProvisioningOperationRepository operations,
    IInstanceSnapshotRepository snapshots,
    IProviderReconciliationSnapshotRepository providerReconciliations,
    IIncidentRepository incidents,
    ISupportGrantRepository supportGrants,
    IClock clock)
    : IRequestHandler<GetCustomerOperationsSummaryQuery, CommandResult<CustomerOperationsSummaryView>>
{
    private const int MaximumRecentItems = 20;

    public async Task<CommandResult<CustomerOperationsSummaryView>> Handle(
        GetCustomerOperationsSummaryQuery request,
        CancellationToken cancellationToken)
    {
        await new GetCustomerOperationsSummaryQueryValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var partner = await partners.GetActiveAsync(cancellationToken);
        var customer = await customers.GetByIdAsync(request.CustomerAccountId, cancellationToken);
        if (partner is null || customer is null || customer.PartnerAccountId != partner.Id)
        {
            return CommandResult<CustomerOperationsSummaryView>.Failed(new ApplicationError(
                "customer_not_found",
                ApplicationErrorCategory.NotFound,
                "The customer account was not found."));
        }

        var deploymentPage = await deployments.ListAsync(
            new QuerySpecification<EventDeployment>(
                deployment => deployment.CustomerAccountId == customer.Id,
                [new(deployment => deployment.UpdatedAt, Descending: true), new(deployment => deployment.Id)],
                new PageRequest(1, MaximumRecentItems)),
            cancellationToken);
        var instancePage = await managedInstances.ListAsync(
            new QuerySpecification<ManagedEventInstance>(
                instance => instance.CustomerAccountId == customer.Id,
                [new(instance => instance.UpdatedAt, Descending: true), new(instance => instance.Id)],
                new PageRequest(1, MaximumRecentItems)),
            cancellationToken);
        var operationPage = await operations.ListByCustomerAsync(
            customer.Id,
            new PageRequest(1, MaximumRecentItems),
            cancellationToken);
        var incidentPage = await incidents.ListAsync(
            new QuerySpecification<Incident>(
                incident => incident.PartnerAccountId == partner.Id
                    && incident.CustomerAccountId == customer.Id,
                [new(incident => incident.UpdatedAt, Descending: true), new(incident => incident.Id)],
                new PageRequest(1, MaximumRecentItems)),
            cancellationToken);
        var supportPage = await supportGrants.ListAsync(
            new QuerySpecification<SupportGrant>(
                grant => grant.PartnerAccountId == partner.Id
                    && grant.CustomerAccountId == customer.Id,
                [new(grant => grant.CreatedAt, Descending: true), new(grant => grant.Id)],
                new PageRequest(1, MaximumRecentItems)),
            cancellationToken);
        var now = clock.UtcNow;
        var instanceViews = new List<CustomerManagedInstanceSummaryView>(instancePage.Items.Count);
        foreach (var instance in instancePage.Items)
        {
            var snapshot = await snapshots.GetLatestAsync(instance.Id, cancellationToken);
            var provider = await providerReconciliations.GetLatestAsync(instance.Id, cancellationToken);
            var fresh = snapshot is not null
                && snapshot.ObservedAt <= now
                && snapshot.IsFreshAt(now, TimeSpan.FromMinutes(5));
            instanceViews.Add(new(
                instance.Id,
                instance.DeploymentId,
                instance.DisplayName,
                instance.EventDeploymentMode,
                instance.RegistrationState,
                instance.TrustState,
                instance.CompatibilityState,
                snapshot?.HealthState ?? InstanceHealthState.Unknown,
                provider is null
                    ? "Unknown"
                    : provider.IsIndeterminate
                        ? "Indeterminate"
                        : provider.IsDrifted ? "Drifted" : "Matched",
                snapshot?.ObservedAt,
                fresh,
                instance.UpdatedAt));
        }

        return CommandResult<CustomerOperationsSummaryView>.Succeeded(new(
            CustomerAccountView.From(customer),
            deploymentPage.TotalCount,
            instancePage.TotalCount,
            operationPage.TotalCount,
            incidentPage.TotalCount,
            supportPage.TotalCount,
            deploymentPage.Items.Select(value => new CustomerDeploymentSummaryView(
                value.Id,
                value.DisplayName,
                value.Status,
                value.DesiredState.EventDeploymentMode,
                value.UpdatedAt)).ToArray(),
            instanceViews,
            operationPage.Items.Select(value => new CustomerOperationSummaryView(
                value.Id,
                value.Kind,
                value.Status,
                value.DeploymentId,
                value.ManagedEventInstanceId,
                value.ClientOnboardingOrderId,
                value.CurrentStep,
                value.TerminalErrorCode,
                value.UpdatedAt)).ToArray(),
            incidentPage.Items.Select(value => new CustomerIncidentSummaryView(
                value.Id,
                value.ManagedEventInstanceId,
                value.DeploymentId,
                value.Code,
                value.Severity,
                value.Status,
                value.UpdatedAt)).ToArray(),
            supportPage.Items.Select(value => new CustomerSupportSummaryView(
                value.Id,
                value.ManagedEventInstanceId,
                value.AccessMode,
                value.Status,
                value.ExpiresAt)).ToArray()));
    }
}

internal sealed class GetCustomerOperationsSummaryQueryValidator
    : AbstractValidator<GetCustomerOperationsSummaryQuery>
{
    public GetCustomerOperationsSummaryQueryValidator() =>
        RuleFor(request => request.CustomerAccountId).Must(value => value.Version == 7);
}
