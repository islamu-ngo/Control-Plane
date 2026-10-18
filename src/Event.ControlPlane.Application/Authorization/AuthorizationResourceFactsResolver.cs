// ABOUTME: Resolves owner-scoped authorization resource facts from typed requests and repositories.
// ABOUTME: Returns not-found for absent or cross-owner resources without invoking a policy decision.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Features.Customers;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Features.Fleet;
using Event.ControlPlane.Application.Features.InfrastructureConnections;
using Event.ControlPlane.Application.Features.Initialization;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Features.Onboarding;
using Event.ControlPlane.Application.Features.Operations;
using Event.ControlPlane.Application.Features.Operators;
using Event.ControlPlane.Application.Features.Partners;
using Event.ControlPlane.Application.Features.Support;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Webhooks;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Operations;

namespace Event.ControlPlane.Application.Authorization;

public sealed class CatalogAuthorizationResourceFactsContributor<TRequest>(
    AuthorizationResourceFactsResolver resolver)
    : IAuthorizationResourceFactsContributor<TRequest>
{
    public Task<CerbosResourceFacts?> LoadAsync(TRequest request, CancellationToken cancellationToken) =>
        resolver.LoadAsync(request!, cancellationToken);
}

public sealed class AuthorizationResourceFactsResolver(
    ICurrentActor actor,
    IPartnerAccountRepository partnerAccounts,
    IOperatorAccountRepository operatorAccounts,
    ICustomerAccountRepository customerAccounts,
    IInfrastructureConnectionRepository connections,
    IEventDeploymentRepository deployments,
    IEventDeploymentRevisionRepository deploymentRevisions,
    IManagedEventInstanceRepository managedInstances,
    ICustomerProvisioningProfileRevisionRepository profileRevisions,
    IClientOnboardingOrderRepository onboardingOrders,
    IManagedTenantBindingRepository tenantBindings,
    IProvisioningOperationRepository provisioningOperations,
    IControlPlaneInitializationRepository initialization,
    IRegistrationChallengeRepository registrationChallenges,
    ISupportGrantRepository supportGrants,
    IOutboundWebhookPublicationRepository webhookPublications)
{
    public static IReadOnlySet<Type> SupportedRequestTypes { get; } = new HashSet<Type>
    {
        typeof(GetCurrentOperatorQuery), typeof(GetOperatorAccountQuery), typeof(ActivateOperatorCommand),
        typeof(EnableOperatorCommand), typeof(DisableOperatorCommand), typeof(GrantOperatorRoleCommand),
        typeof(RevokeOperatorRoleCommand), typeof(UpdateControlPlaneCapacityPolicyCommand),
        typeof(CreateCustomerAccountCommand), typeof(UpdateCustomerAccountCommand),
        typeof(ArchiveCustomerAccountCommand), typeof(RestoreCustomerAccountCommand),
        typeof(CreatePartnerCustomerAccountCommand), typeof(GetCustomerAccountQuery),
        typeof(GetCustomerOperationsSummaryQuery), typeof(ListCustomerAccountsQuery),
        typeof(CreateCustomerProvisioningProfileCommand), typeof(CloneCustomerProvisioningProfileCommand),
        typeof(ApproveCustomerProvisioningProfileCommand), typeof(GetCustomerProvisioningProfileQuery),
        typeof(ListCustomerProvisioningProfilesQuery), typeof(PreviewClientOnboardingCommand),
        typeof(CreateClientOnboardingCommand), typeof(GetClientOnboardingOrderQuery),
        typeof(GetClientOnboardingEventsQuery), typeof(GetClientOnboardingOperationQuery),
        typeof(GetManagedTenantBindingQuery), typeof(ApproveClientOnboardingCommand),
        typeof(ExecuteClientOnboardingCommand), typeof(CancelClientOnboardingCommand),
        typeof(RetryClientOnboardingCommand), typeof(CreateWebhookPortalAccessCommand),
        typeof(ListOutboundWebhookPublicationsQuery), typeof(GetOutboundWebhookPublicationQuery),
        typeof(RetryOutboundWebhookPublicationCommand), typeof(ResolveOutboundWebhookPublicationCommand),
        typeof(CreateEventDeploymentPreviewCommand), typeof(UpdateEventDeploymentPreviewCommand),
        typeof(ApproveEventDeploymentRevisionCommand), typeof(GetEventDeploymentQuery),
        typeof(GetEventDeploymentRevisionQuery), typeof(GetLatestEventDeploymentRevisionQuery),
        typeof(ProvisionApprovedRevisionCommand), typeof(GetLatestDeploymentProvisioningOperationQuery),
        typeof(GetProvisioningOperationQuery),
        typeof(RequestProvisioningOperationCancellationCommand), typeof(ListEventDeploymentsQuery),
        typeof(AdoptExistingEventInstanceCommand), typeof(GetManagedEventInstanceQuery),
        typeof(ListManagedEventInstancesQuery), typeof(BindExistingCoolifyResourcesCommand),
        typeof(IssueManagedInstanceRegistrationChallengeCommand), typeof(RefreshManagedEventInstanceStatusCommand),
        typeof(RestartManagedEventInstanceCommand), typeof(RedeployManagedEventInstanceCommand),
        typeof(ReconcileManagedInstanceProviderCommand), typeof(GetProviderReconciliationHistoryQuery),
        typeof(CreateSupportGrantCommand), typeof(GetSupportGrantQuery), typeof(ListSupportGrantsQuery),
        typeof(RevokeSupportGrantCommand), typeof(AuthorizeSupportGrantInstanceActionCommand),
        typeof(AuthorizeSupportGrantOperationReadCommand), typeof(CreateCoolifyConnectionCommand),
        typeof(ValidateCoolifyConnectionCommand), typeof(RotateCoolifyCredentialCommand),
        typeof(DisableCoolifyConnectionCommand), typeof(RevokeCoolifyConnectionCommand),
        typeof(GetCoolifyConnectionQuery), typeof(ListInfrastructureConnectionsQuery),
        typeof(ListCoolifyProjectsQuery), typeof(ListCoolifyEnvironmentsQuery),
        typeof(ListCoolifyServicesQuery), typeof(ListCoolifyRunningDeploymentsQuery),
        typeof(ListCoolifyServersQuery), typeof(CompleteManagedInstanceRegistrationCommand),
        typeof(GetControlPlaneInitializationQuery), typeof(IssueBootstrapProofCommand),
        typeof(ClaimFirstOwnerCommand), typeof(RotateBootstrapSecretCommand)
    };

    public static void ValidateCoverage()
    {
        Type[] expected = ControlPlaneAuthorizationCatalog.Entries
            .Where(entry => entry.RequestType is not null
                && entry.ResourceAttributes != ControlPlaneResourceAttributes.None)
            .Select(entry => entry.RequestType!)
            .ToArray();
        if (expected.Length != expected.Distinct().Count()
            || !SupportedRequestTypes.ToHashSet().SetEquals(expected))
        {
            throw new InvalidOperationException(
                "Resource fact resolver coverage must match the authorization catalog exactly.");
        }
    }

    public Task<CerbosResourceFacts?> LoadAsync(object request, CancellationToken cancellationToken) =>
        request switch
        {
            GetCurrentOperatorQuery => OperatorAsync(actor.OperatorAccountId, cancellationToken),
            GetOperatorAccountQuery value => OperatorAsync(value.OperatorAccountId, cancellationToken),
            ActivateOperatorCommand value => OperatorAsync(value.OperatorAccountId, cancellationToken),
            EnableOperatorCommand value => OperatorAsync(value.OperatorAccountId, cancellationToken),
            DisableOperatorCommand value => OperatorAsync(value.OperatorAccountId, cancellationToken),
            GrantOperatorRoleCommand value => OperatorAsync(value.OperatorAccountId, cancellationToken),
            RevokeOperatorRoleCommand value => OperatorAsync(value.OperatorAccountId, cancellationToken),

            UpdateControlPlaneCapacityPolicyCommand => PartnerAsync(cancellationToken),
            CreateCustomerAccountCommand => PartnerAsync(cancellationToken),
            CreatePartnerCustomerAccountCommand => PartnerAsync(cancellationToken),
            ListCustomerAccountsQuery => PartnerAsync(cancellationToken),
            UpdateCustomerAccountCommand value => CustomerAsync(value.CustomerAccountId, false, cancellationToken),
            ArchiveCustomerAccountCommand value => CustomerAsync(value.CustomerAccountId, true, cancellationToken),
            RestoreCustomerAccountCommand value => CustomerAsync(value.CustomerAccountId, true, cancellationToken),
            GetCustomerAccountQuery value => CustomerAsync(value.CustomerAccountId, false, cancellationToken),
            GetCustomerOperationsSummaryQuery value => CustomerAsync(value.CustomerAccountId, false, cancellationToken),

            CreateCustomerProvisioningProfileCommand value => CustomerAsync(value.CustomerAccountId, false, cancellationToken),
            CloneCustomerProvisioningProfileCommand value => ProfileAsync(value.CustomerAccountId, value.SourceRevision, false, cancellationToken),
            ApproveCustomerProvisioningProfileCommand value => ProfileAsync(value.CustomerAccountId, value.Revision, true, cancellationToken),
            GetCustomerProvisioningProfileQuery value => ProfileAsync(value.CustomerAccountId, value.Revision, false, cancellationToken),
            ListCustomerProvisioningProfilesQuery value => CustomerAsync(value.CustomerAccountId, false, cancellationToken),

            PreviewClientOnboardingCommand value => InputCustomerAsync(value.Request, cancellationToken),
            CreateClientOnboardingCommand value => InputCustomerAsync(value.Request, cancellationToken),
            GetClientOnboardingOrderQuery value => OrderAsync(value.OnboardingOrderId, false, cancellationToken),
            GetClientOnboardingEventsQuery value => OrderAsync(value.OnboardingOrderId, false, cancellationToken),
            GetClientOnboardingOperationQuery value => OrderAsync(value.OnboardingOrderId, false, cancellationToken),
            ApproveClientOnboardingCommand value => OrderAsync(value.OnboardingOrderId, true, cancellationToken),
            ExecuteClientOnboardingCommand value => OrderAsync(value.OnboardingOrderId, true, cancellationToken),
            CancelClientOnboardingCommand value => OrderAsync(value.OnboardingOrderId, true, cancellationToken),
            RetryClientOnboardingCommand value => OrderAsync(value.OnboardingOrderId, true, cancellationToken),
            CreateWebhookPortalAccessCommand => PartnerAsync(cancellationToken),
            ListOutboundWebhookPublicationsQuery => PartnerAsync(cancellationToken),
            GetOutboundWebhookPublicationQuery value => WebhookPublicationAsync(
                value.PublicationId,
                cancellationToken),
            RetryOutboundWebhookPublicationCommand value => WebhookPublicationAsync(
                value.PublicationId,
                cancellationToken),
            ResolveOutboundWebhookPublicationCommand value => WebhookPublicationAsync(
                value.PublicationId,
                cancellationToken),
            GetManagedTenantBindingQuery value => BindingAsync(value.BindingId, cancellationToken),

            CreateEventDeploymentPreviewCommand value => DeploymentPreviewAsync(value, cancellationToken),
            UpdateEventDeploymentPreviewCommand value => DeploymentAsync(value.DeploymentId, false, cancellationToken),
            ApproveEventDeploymentRevisionCommand value => RevisionAsync(value.DeploymentId, value.Revision, true, cancellationToken),
            GetEventDeploymentQuery value => DeploymentAsync(value.DeploymentId, false, cancellationToken),
            GetEventDeploymentRevisionQuery value => RevisionAsync(value.DeploymentId, value.Revision, false, cancellationToken),
            GetLatestEventDeploymentRevisionQuery value => LatestRevisionAsync(value.DeploymentId, cancellationToken),
            ProvisionApprovedRevisionCommand value => RevisionAsync(value.DeploymentId, value.Revision, true, cancellationToken),
            GetLatestDeploymentProvisioningOperationQuery value => LatestDirectOperationAsync(value.DeploymentId, cancellationToken),
            GetProvisioningOperationQuery value => OperationAsync(value.OperationId, cancellationToken),
            RequestProvisioningOperationCancellationCommand value => OperationAsync(value.OperationId, cancellationToken),
            ListEventDeploymentsQuery => PartnerAsync(cancellationToken),

            AdoptExistingEventInstanceCommand value => CustomerAsync(value.CustomerAccountId, false, cancellationToken),
            GetManagedEventInstanceQuery value => InstanceAsync(value.ManagedEventInstanceId, cancellationToken),
            ListManagedEventInstancesQuery => PartnerAsync(cancellationToken),
            BindExistingCoolifyResourcesCommand value => InstanceAsync(value.ManagedEventInstanceId, cancellationToken),
            IssueManagedInstanceRegistrationChallengeCommand value => InstanceAsync(value.ManagedEventInstanceId, cancellationToken),
            RefreshManagedEventInstanceStatusCommand value => InstanceAsync(value.ManagedEventInstanceId, cancellationToken),
            RestartManagedEventInstanceCommand value => InstanceAsync(value.ManagedEventInstanceId, cancellationToken),
            RedeployManagedEventInstanceCommand value => InstanceAsync(value.ManagedEventInstanceId, cancellationToken),
            ReconcileManagedInstanceProviderCommand value => InstanceAsync(value.ManagedEventInstanceId, cancellationToken),
            GetProviderReconciliationHistoryQuery value => InstanceAsync(value.ManagedEventInstanceId, cancellationToken),

            CreateSupportGrantCommand value => SupportTargetAsync(value, cancellationToken),
            GetSupportGrantQuery value => GrantAsync(value.SupportGrantId, cancellationToken),
            ListSupportGrantsQuery => PartnerAsync(cancellationToken),
            RevokeSupportGrantCommand value => GrantAsync(value.SupportGrantId, cancellationToken),
            AuthorizeSupportGrantInstanceActionCommand value => GrantAsync(value.SupportGrantId, cancellationToken),
            AuthorizeSupportGrantOperationReadCommand value => GrantAsync(value.SupportGrantId, cancellationToken),

            CreateCoolifyConnectionCommand => PartnerAsync(cancellationToken),
            ValidateCoolifyConnectionCommand value => ConnectionAsync(value.ConnectionId, cancellationToken),
            RotateCoolifyCredentialCommand value => ConnectionAsync(value.ConnectionId, cancellationToken),
            DisableCoolifyConnectionCommand value => ConnectionAsync(value.ConnectionId, cancellationToken),
            RevokeCoolifyConnectionCommand value => ConnectionAsync(value.ConnectionId, cancellationToken),
            GetCoolifyConnectionQuery value => ConnectionAsync(value.ConnectionId, cancellationToken),
            ListInfrastructureConnectionsQuery => PartnerAsync(cancellationToken),
            ListCoolifyProjectsQuery value => ConnectionAsync(value.ConnectionId, cancellationToken),
            ListCoolifyEnvironmentsQuery value => ConnectionAsync(value.ConnectionId, cancellationToken),
            ListCoolifyServicesQuery value => ConnectionAsync(value.ConnectionId, cancellationToken),
            ListCoolifyRunningDeploymentsQuery value => ConnectionAsync(value.ConnectionId, cancellationToken),
            ListCoolifyServersQuery value => ConnectionAsync(value.ConnectionId, cancellationToken),
            CompleteManagedInstanceRegistrationCommand value => RegistrationAsync(value, cancellationToken),
            GetControlPlaneInitializationQuery => InitializationAsync(cancellationToken),
            IssueBootstrapProofCommand => InitializationAsync(cancellationToken),
            ClaimFirstOwnerCommand => InitializationAsync(cancellationToken),
            RotateBootstrapSecretCommand => InitializationAsync(cancellationToken),
            _ => throw new InvalidOperationException($"No authorization resource facts resolver exists for '{request.GetType().FullName}'.")
        };

    private async Task<CerbosResourceFacts?> OperatorAsync(Guid? operatorAccountId, CancellationToken cancellationToken)
    {
        if (operatorAccountId is null)
        {
            return null;
        }

        OperatorAccount? account = await operatorAccounts.GetByIdAsync(operatorAccountId.Value, cancellationToken);
        return account is null ? null : new(account.Id, Status: account.Status.ToString());
    }

    private async Task<CerbosResourceFacts?> PartnerAsync(CancellationToken cancellationToken)
    {
        PartnerAccount? partner = actor.Kind == CurrentActorKind.PartnerMachine
            ? actor.PartnerAccountId is { } id
                ? await partnerAccounts.GetByIdAsync(id, cancellationToken)
                : null
            : await partnerAccounts.GetActiveAsync(cancellationToken);
        return partner is null || partner.Status != AccountStatus.Active
            ? null
            : new(PartnerAccountId: partner.Id);
    }

    private async Task<bool> CanSeePartnerAsync(Guid partnerAccountId, CancellationToken cancellationToken)
    {
        PartnerAccount? partner = await partnerAccounts.GetByIdAsync(partnerAccountId, cancellationToken);
        if (partner is null || partner.Status != AccountStatus.Active)
        {
            return false;
        }

        return actor.Kind != CurrentActorKind.PartnerMachine && actor.SupportGrantId is null
            || actor.PartnerAccountId == partnerAccountId;
    }

    private async Task<CerbosResourceFacts?> CustomerAsync(
        Guid customerAccountId,
        bool includeStatus,
        CancellationToken cancellationToken)
    {
        CustomerAccount? customer = await customerAccounts.GetByIdAsync(customerAccountId, cancellationToken);
        return customer is null
            || !await CanSeePartnerAsync(customer.PartnerAccountId, cancellationToken)
            ? null
            : new(
                PartnerAccountId: customer.PartnerAccountId,
                CustomerAccountId: customer.Id,
                Status: includeStatus ? customer.Status.ToString() : null);
    }

    private async Task<CerbosResourceFacts?> ProfileAsync(
        Guid customerAccountId,
        long revision,
        bool includeStatus,
        CancellationToken cancellationToken)
    {
        CerbosResourceFacts? customerFacts = await CustomerAsync(customerAccountId, false, cancellationToken);
        if (customerFacts?.PartnerAccountId is not { } partnerAccountId)
        {
            return null;
        }

        var profile = await profileRevisions.GetAsync(
            partnerAccountId,
            customerAccountId,
            revision,
            cancellationToken);
        return profile is null
            ? null
            : customerFacts with
            {
                ResourceId = profile.Id,
                Status = includeStatus ? profile.Status.ToString() : null
            };
    }

    private Task<CerbosResourceFacts?> InputCustomerAsync(
        ClientOnboardingRequestInput? input,
        CancellationToken cancellationToken) =>
        input is null
            ? Task.FromResult<CerbosResourceFacts?>(null)
            : CustomerAsync(input.CustomerAccountId, false, cancellationToken);

    private async Task<CerbosResourceFacts?> OrderAsync(
        Guid orderId,
        bool includeStatus,
        CancellationToken cancellationToken)
    {
        CerbosResourceFacts? partnerFacts = await PartnerAsync(cancellationToken);
        if (partnerFacts?.PartnerAccountId is not { } partnerAccountId)
        {
            return null;
        }

        ClientOnboardingOrder? order = await onboardingOrders.GetAsync(partnerAccountId, orderId, cancellationToken);
        return order is null
            ? null
            : new(
                order.Id,
                order.PartnerAccountId,
                order.CustomerAccountId,
                includeStatus ? order.State.ToString() : null);
    }

    private async Task<CerbosResourceFacts?> BindingAsync(Guid bindingId, CancellationToken cancellationToken)
    {
        CerbosResourceFacts? partnerFacts = await PartnerAsync(cancellationToken);
        if (partnerFacts?.PartnerAccountId is not { } partnerAccountId)
        {
            return null;
        }

        ManagedTenantBinding? binding = await tenantBindings.GetAsync(partnerAccountId, bindingId, cancellationToken);
        return binding is null
            ? null
            : new(binding.Id, binding.PartnerAccountId, binding.CustomerAccountId, binding.Status.ToString());
    }

    private async Task<CerbosResourceFacts?> WebhookPublicationAsync(
        Guid publicationId,
        CancellationToken cancellationToken)
    {
        var publication = await webhookPublications.GetByIdAsync(publicationId, cancellationToken);
        return publication is null
            || !await CanSeePartnerAsync(publication.PartnerAccountId, cancellationToken)
            ? null
            : new(
                publication.Id,
                publication.PartnerAccountId,
                publication.CustomerAccountId,
                publication.Status.ToString());
    }

    private async Task<CerbosResourceFacts?> DeploymentPreviewAsync(
        CreateEventDeploymentPreviewCommand request,
        CancellationToken cancellationToken)
    {
        CerbosResourceFacts? customerFacts = await CustomerAsync(request.CustomerAccountId, false, cancellationToken);
        if (customerFacts?.PartnerAccountId is not { } partnerAccountId)
        {
            return null;
        }

        var connection = await connections.GetByIdAsync(request.InfrastructureConnectionId, cancellationToken);
        return connection is null || connection.PartnerAccountId != partnerAccountId
            ? null
            : customerFacts;
    }

    private async Task<CerbosResourceFacts?> DeploymentAsync(
        Guid deploymentId,
        bool includeStatus,
        CancellationToken cancellationToken)
    {
        EventDeployment? deployment = await deployments.GetByIdAsync(deploymentId, cancellationToken);
        if (deployment is null)
        {
            return null;
        }

        CerbosResourceFacts? customerFacts = await CustomerAsync(
            deployment.CustomerAccountId,
            false,
            cancellationToken);
        return customerFacts is null
            ? null
            : customerFacts with
            {
                ResourceId = deployment.Id,
                Status = includeStatus ? deployment.Status.ToString() : null
            };
    }

    private async Task<CerbosResourceFacts?> RevisionAsync(
        Guid deploymentId,
        long revision,
        bool includeStatus,
        CancellationToken cancellationToken)
    {
        CerbosResourceFacts? deploymentFacts = await DeploymentAsync(deploymentId, false, cancellationToken);
        if (deploymentFacts is null)
        {
            return null;
        }

        EventDeploymentRevision? entity = await deploymentRevisions.GetAsync(
            deploymentId,
            revision,
            cancellationToken);
        return entity is null
            ? null
            : deploymentFacts with
            {
                ResourceId = entity.Id,
                Status = includeStatus ? entity.Status.ToString() : null
            };
    }

    private async Task<CerbosResourceFacts?> LatestRevisionAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        CerbosResourceFacts? deploymentFacts = await DeploymentAsync(deploymentId, false, cancellationToken);
        if (deploymentFacts is null)
        {
            return null;
        }

        EventDeploymentRevision? revision = await deploymentRevisions.GetLatestAsync(deploymentId, cancellationToken);
        return revision is null ? null : deploymentFacts with { ResourceId = revision.Id };
    }

    private async Task<CerbosResourceFacts?> InstanceAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken)
    {
        ManagedEventInstance? instance = await managedInstances.GetByIdAsync(
            managedEventInstanceId,
            cancellationToken);
        if (instance is null)
        {
            return null;
        }

        CerbosResourceFacts? customerFacts = await CustomerAsync(instance.CustomerAccountId, false, cancellationToken);
        return customerFacts is null
            ? null
            : customerFacts with
            {
                ResourceId = instance.Id,
                Status = instance.RegistrationState.ToString()
            };
    }

    private async Task<CerbosResourceFacts?> OperationAsync(Guid operationId, CancellationToken cancellationToken)
    {
        ProvisioningOperation? operation = await provisioningOperations.GetByIdAsync(operationId, cancellationToken);
        if (operation is null)
        {
            return null;
        }

        CerbosResourceFacts? ownerFacts = operation.DeploymentId is { } deploymentId
            ? await DeploymentAsync(deploymentId, false, cancellationToken)
            : operation.ManagedEventInstanceId is { } instanceId
                ? await InstanceAsync(instanceId, cancellationToken)
                : operation.ClientOnboardingOrderId is { } orderId
                    ? await OrderAsync(orderId, false, cancellationToken)
                    : await PartnerAsync(cancellationToken);
        return ownerFacts is null
            ? null
            : ownerFacts with { ResourceId = operation.Id, Status = operation.Status.ToString() };
    }

    private async Task<CerbosResourceFacts?> LatestDirectOperationAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        CerbosResourceFacts? deploymentFacts = await DeploymentAsync(
            deploymentId,
            false,
            cancellationToken);
        if (deploymentFacts is null)
        {
            return null;
        }

        ProvisioningOperation? operation = await provisioningOperations
            .GetLatestDirectByDeploymentAsync(deploymentId, cancellationToken);
        return operation is
        {
            DeploymentId: var operationDeploymentId,
            ManagedEventInstanceId: null,
            ClientOnboardingOrderId: null,
            Kind: ProvisioningOperationKind.Provision,
            IdempotencyRecordId: not null
        }
        && operationDeploymentId == deploymentId
            ? deploymentFacts with
            {
                ResourceId = operation.Id,
                Status = operation.Status.ToString()
            }
            : null;
    }

    private async Task<CerbosResourceFacts?> SupportTargetAsync(
        CreateSupportGrantCommand request,
        CancellationToken cancellationToken)
    {
        CerbosResourceFacts? customerFacts = await CustomerAsync(request.CustomerAccountId, false, cancellationToken);
        ManagedEventInstance? instance = await managedInstances.GetByIdAsync(
            request.ManagedEventInstanceId,
            cancellationToken);
        return customerFacts is null || instance?.CustomerAccountId != request.CustomerAccountId
            ? null
            : customerFacts;
    }

    private async Task<CerbosResourceFacts?> GrantAsync(Guid supportGrantId, CancellationToken cancellationToken)
    {
        var grant = await supportGrants.GetByIdNoTrackingAsync(supportGrantId, cancellationToken);
        return grant is null || !await CanSeePartnerAsync(grant.PartnerAccountId, cancellationToken)
            ? null
            : new(
                grant.Id,
                grant.PartnerAccountId,
                grant.CustomerAccountId,
                grant.Status.ToString());
    }

    private async Task<CerbosResourceFacts?> ConnectionAsync(Guid connectionId, CancellationToken cancellationToken)
    {
        var connection = await connections.GetByIdAsync(connectionId, cancellationToken);
        return connection is null || !await CanSeePartnerAsync(connection.PartnerAccountId, cancellationToken)
            ? null
            : new(
                connection.Id,
                connection.PartnerAccountId,
                Status: connection.Status.ToString());
    }

    private async Task<CerbosResourceFacts?> RegistrationAsync(
        CompleteManagedInstanceRegistrationCommand request,
        CancellationToken cancellationToken)
    {
        if (actor.Kind != CurrentActorKind.RegistrationChallenge
            || actor.RegistrationChallengeId is not { } challengeId)
        {
            return null;
        }

        var challenge = await registrationChallenges.GetByIdAsync(challengeId, cancellationToken);
        return challenge is null || challenge.ManagedEventInstanceId != request.ManagedEventInstanceId
            ? null
            : new(request.ManagedEventInstanceId);
    }

    private async Task<CerbosResourceFacts?> InitializationAsync(
        CancellationToken cancellationToken)
    {
        ControlPlaneInitialization? state = await initialization.GetAsync(cancellationToken);
        return state is null
            ? null
            : new(Status: state.IsClosed ? "closed" : "open");
    }
}
