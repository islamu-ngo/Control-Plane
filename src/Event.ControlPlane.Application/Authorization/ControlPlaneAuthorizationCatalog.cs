// ABOUTME: Defines the closed provider-neutral authorization catalog for sensitive requests and HAL mutations.
// ABOUTME: Freezes stable resource kinds, actions, classifications, and bounded context attributes before policy migration.

using Event.ControlPlane.Application.Features.Customers;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Features.Evidence;
using Event.ControlPlane.Application.Features.Fleet;
using Event.ControlPlane.Application.Features.InfrastructureConnections;
using Event.ControlPlane.Application.Features.Initialization;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Features.Onboarding;
using Event.ControlPlane.Application.Features.Operations;
using Event.ControlPlane.Application.Features.Operators;
using Event.ControlPlane.Application.Features.OperatorAuthority;
using Event.ControlPlane.Application.Features.Partners;
using Event.ControlPlane.Application.Features.Support;
using Event.ControlPlane.Application.Webhooks;
using MediatR;

namespace Event.ControlPlane.Application.Authorization;

public static class ControlPlaneAuthorizationCatalog
{
    private const ControlPlanePrincipalAttributes HumanPrincipal =
        ControlPlanePrincipalAttributes.Authenticated
        | ControlPlanePrincipalAttributes.Subject
        | ControlPlanePrincipalAttributes.OperatorAccountId
        | ControlPlanePrincipalAttributes.OperatorStatus
        | ControlPlanePrincipalAttributes.OperatorRoles
        | ControlPlanePrincipalAttributes.Scopes;
    private const ControlPlanePrincipalAttributes EnrollmentPrincipal =
        ControlPlanePrincipalAttributes.Authenticated
        | ControlPlanePrincipalAttributes.Subject
        | ControlPlanePrincipalAttributes.OperatorAccountId
        | ControlPlanePrincipalAttributes.OperatorStatus
        | ControlPlanePrincipalAttributes.Scopes;
    private const ControlPlanePrincipalAttributes PartnerPrincipal =
        ControlPlanePrincipalAttributes.Authenticated
        | ControlPlanePrincipalAttributes.Subject
        | ControlPlanePrincipalAttributes.PartnerAccountId
        | ControlPlanePrincipalAttributes.Scopes;

    public static IReadOnlyList<ControlPlaneAuthorizationCatalogEntry> Entries { get; } =
        BuildEntries().AsReadOnly();

    public static IReadOnlyList<Type> UnrestrictedRequestTypes { get; } = Array.Empty<Type>();

    public static void Validate()
    {
        Type[] expectedRequests = typeof(IAuthorizedRequest).Assembly
            .GetTypes()
            .Where(type => !type.IsAbstract && typeof(IBaseRequest).IsAssignableFrom(type))
            .ToArray();
        Type[] catalogRequests = Entries
            .Where(entry => entry.RequestType is not null)
            .Select(entry => entry.RequestType!)
            .ToArray();
        Type[] unrestrictedRequests = UnrestrictedRequestTypes.ToArray();

        if (catalogRequests.Length != catalogRequests.Distinct().Count()
            || unrestrictedRequests.Length != unrestrictedRequests.Distinct().Count()
            || catalogRequests.Intersect(unrestrictedRequests).Any()
            || !expectedRequests.ToHashSet().SetEquals(
                catalogRequests.Concat(unrestrictedRequests)))
        {
            throw new InvalidOperationException(
                "Every concrete MediatR request must be classified exactly once.");
        }

        if (Entries.Any(entry => string.IsNullOrWhiteSpace(entry.Operation)
                || string.IsNullOrWhiteSpace(entry.ResourceKind)
                || string.IsNullOrWhiteSpace(entry.Action)
                || entry.PrincipalAttributes == ControlPlanePrincipalAttributes.None
                || entry.MutationRelation is not null && string.IsNullOrWhiteSpace(entry.MutationRelation))
            || Entries.Select(entry => entry.Operation).Distinct(StringComparer.Ordinal).Count() != Entries.Count
            || Entries.Where(entry => entry.MutationRelation is not null)
                .Select(entry => (entry.MutationRelation, entry.ResourceKind))
                .Distinct()
                .Count() != Entries.Count(entry => entry.MutationRelation is not null))
        {
            throw new InvalidOperationException("The authorization catalog contains an invalid or duplicate entry.");
        }
    }

    private static List<ControlPlaneAuthorizationCatalogEntry> BuildEntries() =>
    [
        Enrollment<GetCurrentOperatorQuery>("operator_account", "read_self"),
        Entry<GetOperatorAuthorityQuery>(
            "operator_account",
            "read_self",
            ControlPlaneAuthorizationClassification.OperatorEnrollment,
            EnrollmentPrincipal,
            ControlPlaneResourceAttributes.None),
        Owner<GetOperatorAccountQuery>("operator_account", "read", resource: Entity),
        Owner<ListOperatorAccountsQuery>("operator_account", "list"),
        Owner<ActivateOperatorCommand>("operator_account", "activate", "activate", EntityWithStatus),
        Owner<EnableOperatorCommand>("operator_account", "enable", "enable", EntityWithStatus),
        Owner<DisableOperatorCommand>("operator_account", "disable", "disable", EntityWithStatus),
        Owner<GrantOperatorRoleCommand>("operator_account", "grant_role", "grant-role", EntityWithStatus),
        Owner<RevokeOperatorRoleCommand>("operator_account", "revoke_role", "revoke-role", EntityWithStatus),

        Human<BootstrapPartnerAccountCommand>("partner_account", "bootstrap", "bootstrap"),
        Human<GetCurrentPartnerAccountQuery>("partner_account", "read_self"),
        Human<GetPartnerAccountContextQuery>("partner_account", "read_context"),
        Human<UpdateControlPlaneCapacityPolicyCommand>("partner_account", "update_capacity_policy", "update-capacity-policy", Partner),

        Human<CreateCustomerAccountCommand>("customer_account", "create", "create", Partner),
        Human<UpdateCustomerAccountCommand>("customer_account", "update", "update", Customer),
        Human<ArchiveCustomerAccountCommand>("customer_account", "archive", "archive", CustomerWithStatus),
        Human<RestoreCustomerAccountCommand>("customer_account", "restore", "restore", CustomerWithStatus),
        PartnerMachine<CreatePartnerCustomerAccountCommand>("partner_customer_account", "create", "create", Partner),
        Human<GetCustomerAccountQuery>("customer_account", "read", resource: Customer),
        Human<GetCustomerOperationsSummaryQuery>("customer_account", "read_operations", resource: Customer),
        Human<ListCustomerAccountsQuery>("customer_account", "list", resource: Partner),
        Human<GetFleetOperationsQuery>("fleet", "read_operations"),
        Human<ExportOperationalEvidenceQuery>("operational_evidence", "export"),

        Human<CreateCustomerProvisioningProfileCommand>("customer_provisioning_profile_revision", "create", "create", Customer),
        Human<CloneCustomerProvisioningProfileCommand>("customer_provisioning_profile_revision", "clone", "clone", Customer),
        Human<ApproveCustomerProvisioningProfileCommand>("customer_provisioning_profile_revision", "approve", "approve", CustomerWithStatus),
        Human<GetCustomerProvisioningProfileQuery>("customer_provisioning_profile_revision", "read", resource: Customer),
        Human<ListCustomerProvisioningProfilesQuery>("customer_provisioning_profile_revision", "list", resource: Customer),

        PartnerMachine<PreviewClientOnboardingCommand>("client_onboarding_preview", "preview", "preview", PartnerCustomer),
        PartnerMachine<CreateClientOnboardingCommand>("client_onboarding_order", "create", "create", PartnerCustomer),
        PartnerMachine<GetClientOnboardingOrderQuery>("client_onboarding_order", "read", resource: PartnerCustomerEntity),
        PartnerMachine<GetClientOnboardingEventsQuery>("client_onboarding_event", "list", resource: PartnerCustomerEntity),
        PartnerMachine<GetClientOnboardingOperationQuery>("client_onboarding_operation", "read", resource: PartnerCustomerEntity),
        PartnerMachine<GetManagedTenantBindingQuery>("managed_tenant_binding", "read", resource: PartnerCustomerEntity),
        PartnerMachine<ApproveClientOnboardingCommand>("client_onboarding_order", "approve", "approve", PartnerCustomerEntityWithStatus),
        PartnerMachine<ExecuteClientOnboardingCommand>("client_onboarding_order", "execute", "execute", PartnerCustomerEntityWithStatus),
        PartnerMachine<CancelClientOnboardingCommand>("client_onboarding_order", "cancel", "cancel", PartnerCustomerEntityWithStatus),
        PartnerMachine<RetryClientOnboardingCommand>("client_onboarding_order", "retry", "retry", PartnerCustomerEntityWithStatus),
        PartnerMachine<CreateWebhookPortalAccessCommand>("partner_account", "manage_webhooks", "manage-webhooks", Partner),

        Human<ListOutboundWebhookPublicationsQuery>("outbound_webhook_publication", "list", resource: Partner),
        Human<GetOutboundWebhookPublicationQuery>("outbound_webhook_publication", "read", resource: PartnerEntityWithStatus),
        Human<RetryOutboundWebhookPublicationCommand>("outbound_webhook_publication", "retry", "retry", PartnerEntityWithStatus),
        Human<ResolveOutboundWebhookPublicationCommand>("outbound_webhook_publication", "resolve", "resolve", PartnerEntityWithStatus),

        Human<CreateEventDeploymentPreviewCommand>("event_deployment_preview", "create_preview", "create-preview", Customer),
        Human<UpdateEventDeploymentPreviewCommand>("event_deployment_preview", "preview", "preview", CustomerEntity),
        Human<ApproveEventDeploymentRevisionCommand>("event_deployment_revision", "approve", "approve", CustomerEntityWithStatus),
        Human<GetEventDeploymentQuery>("event_deployment", "read", resource: CustomerEntity),
        Human<GetEventDeploymentRevisionQuery>("event_deployment_revision", "read", resource: CustomerEntity),
        Human<GetLatestEventDeploymentRevisionQuery>("event_deployment_revision", "read_latest", resource: CustomerEntity),
        Human<ProvisionApprovedRevisionCommand>("event_deployment_revision", "provision", "provision", CustomerEntityWithStatus),
        Human<GetLatestDeploymentProvisioningOperationQuery>("provisioning_operation", "read_latest", resource: EntityWithStatus),
        Human<GetProvisioningOperationQuery>("provisioning_operation", "read", resource: EntityWithStatus, supportGrant: true),
        Human<RequestProvisioningOperationCancellationCommand>("provisioning_operation", "cancel", "cancel", EntityWithStatus),
        Human<ListEventDeploymentsQuery>("event_deployment", "list", resource: Partner),

        Human<AdoptExistingEventInstanceCommand>("managed_event_instance", "adopt", "adopt", Customer),
        Human<GetManagedEventInstanceQuery>("managed_event_instance", "read", resource: CustomerEntityWithStatus, supportGrant: true),
        Human<ListManagedEventInstancesQuery>("managed_event_instance", "list", resource: Partner),
        Human<BindExistingCoolifyResourcesCommand>("managed_event_instance", "bind_provider_resources", "bind-provider-resources", CustomerEntityWithStatus),
        Human<IssueManagedInstanceRegistrationChallengeCommand>("managed_event_instance", "issue_registration_challenge", "issue-registration-challenge", CustomerEntityWithStatus),
        Human<RefreshManagedEventInstanceStatusCommand>("managed_event_instance", "refresh_status", "refresh-status", CustomerEntityWithStatus, supportGrant: true),
        Human<RestartManagedEventInstanceCommand>("managed_event_instance", "restart", "restart", CustomerEntityWithStatus),
        Human<RedeployManagedEventInstanceCommand>("managed_event_instance", "redeploy", "redeploy", CustomerEntityWithStatus),
        Human<ReconcileManagedInstanceProviderCommand>("provider_reconciliation", "reconcile_provider", "reconcile-provider", CustomerEntityWithStatus),
        Human<GetProviderReconciliationHistoryQuery>("provider_reconciliation", "read_history", resource: CustomerEntity),

        Human<CreateSupportGrantCommand>("support_grant", "create", "create", Customer),
        Human<GetSupportGrantQuery>("support_grant", "read", resource: CustomerEntityWithStatus),
        Human<ListSupportGrantsQuery>("support_grant", "list", resource: Partner),
        Human<RevokeSupportGrantCommand>("support_grant", "revoke", "revoke", CustomerEntityWithStatus),
        Human<AuthorizeSupportGrantInstanceActionCommand>("support_grant", "use_instance_action", resource: CustomerEntityWithStatus, supportGrant: true),
        Human<AuthorizeSupportGrantOperationReadCommand>("support_grant", "use_operation_read", resource: CustomerEntityWithStatus, supportGrant: true),

        Human<CreateCoolifyConnectionCommand>("infrastructure_connection", "create", "create", Partner),
        Human<ValidateCoolifyConnectionCommand>("infrastructure_connection", "validate", "validate", PartnerEntityWithStatus),
        Human<RotateCoolifyCredentialCommand>("infrastructure_connection", "rotate_credential", "rotate-credential", PartnerEntityWithStatus),
        Human<DisableCoolifyConnectionCommand>("infrastructure_connection", "disable", "disable", PartnerEntityWithStatus),
        Human<RevokeCoolifyConnectionCommand>("infrastructure_connection", "revoke", "revoke", PartnerEntityWithStatus),
        Human<GetCoolifyConnectionQuery>("infrastructure_connection", "read", resource: PartnerEntityWithStatus),
        Human<ListInfrastructureConnectionsQuery>("infrastructure_connection", "list", resource: Partner),
        Human<ListCoolifyProjectsQuery>("infrastructure_connection", "discover_projects", resource: PartnerEntity),
        Human<ListCoolifyEnvironmentsQuery>("infrastructure_connection", "discover_environments", resource: PartnerEntity),
        Human<ListCoolifyServicesQuery>("infrastructure_connection", "discover_services", resource: PartnerEntity),
        Human<ListCoolifyRunningDeploymentsQuery>("infrastructure_connection", "discover_running_deployments", resource: PartnerEntity),
        Human<ListCoolifyServersQuery>("infrastructure_connection", "discover_servers", resource: PartnerEntity),

        RegistrationChallenge<CompleteManagedInstanceRegistrationCommand>("managed_instance_registration", "complete_registration", "complete-registration", Entity),
        Bootstrap<GetControlPlaneInitializationQuery>("initialization.read", "read"),
        Bootstrap<IssueBootstrapProofCommand>("initialization.issue_proof", "issue_proof", "issue-bootstrap-proof"),
        Bootstrap<ClaimFirstOwnerCommand>("initialization.claim_first_owner", "claim_first_owner", "claim-first-owner"),
        Bootstrap<RotateBootstrapSecretCommand>("initialization.rotate_secret", "rotate_secret", "rotate-bootstrap-secret")
    ];

    private const ControlPlaneResourceAttributes Entity = ControlPlaneResourceAttributes.ResourceId;
    private const ControlPlaneResourceAttributes EntityWithStatus = Entity | ControlPlaneResourceAttributes.Status;
    private const ControlPlaneResourceAttributes Partner = ControlPlaneResourceAttributes.PartnerAccountId;
    private const ControlPlaneResourceAttributes PartnerEntity = Partner | Entity;
    private const ControlPlaneResourceAttributes PartnerEntityWithStatus = PartnerEntity | ControlPlaneResourceAttributes.Status;
    private const ControlPlaneResourceAttributes Customer = Partner | ControlPlaneResourceAttributes.CustomerAccountId;
    private const ControlPlaneResourceAttributes CustomerWithStatus = Customer | ControlPlaneResourceAttributes.Status;
    private const ControlPlaneResourceAttributes CustomerEntity = Customer | Entity;
    private const ControlPlaneResourceAttributes CustomerEntityWithStatus = CustomerEntity | ControlPlaneResourceAttributes.Status;
    private const ControlPlaneResourceAttributes PartnerCustomer = Partner | ControlPlaneResourceAttributes.CustomerAccountId;
    private const ControlPlaneResourceAttributes PartnerCustomerEntity = PartnerCustomer | Entity;
    private const ControlPlaneResourceAttributes PartnerCustomerEntityWithStatus = PartnerCustomerEntity | ControlPlaneResourceAttributes.Status;

    private static ControlPlaneAuthorizationCatalogEntry Human<TRequest>(
        string resourceKind,
        string action,
        string? relation = null,
        ControlPlaneResourceAttributes resource = ControlPlaneResourceAttributes.None,
        bool supportGrant = false) =>
        Entry<TRequest>(
            resourceKind,
            action,
            ControlPlaneAuthorizationClassification.HumanOperator,
            HumanPrincipal | (supportGrant
                ? ControlPlanePrincipalAttributes.SupportGrantId
                    | ControlPlanePrincipalAttributes.PartnerAccountId
                : 0),
            resource,
            relation);

    private static ControlPlaneAuthorizationCatalogEntry Enrollment<TRequest>(
        string resourceKind,
        string action) =>
        Entry<TRequest>(
            resourceKind,
            action,
            ControlPlaneAuthorizationClassification.OperatorEnrollment,
            EnrollmentPrincipal,
            EntityWithStatus);

    private static ControlPlaneAuthorizationCatalogEntry Owner<TRequest>(
        string resourceKind,
        string action,
        string? relation = null,
        ControlPlaneResourceAttributes resource = ControlPlaneResourceAttributes.None) =>
        Entry<TRequest>(
            resourceKind,
            action,
            ControlPlaneAuthorizationClassification.OwnerOperator,
            HumanPrincipal,
            resource,
            relation);

    private static ControlPlaneAuthorizationCatalogEntry PartnerMachine<TRequest>(
        string resourceKind,
        string action,
        string? relation = null,
        ControlPlaneResourceAttributes resource = ControlPlaneResourceAttributes.None) =>
        Entry<TRequest>(
            resourceKind,
            action,
            ControlPlaneAuthorizationClassification.PartnerMachine,
            PartnerPrincipal,
            resource,
            relation);

    private static ControlPlaneAuthorizationCatalogEntry RegistrationChallenge<TRequest>(
        string resourceKind,
        string action,
        string relation,
        ControlPlaneResourceAttributes resource) =>
        Entry<TRequest>(
            resourceKind,
            action,
            ControlPlaneAuthorizationClassification.RegistrationChallenge,
            ControlPlanePrincipalAttributes.Authenticated | ControlPlanePrincipalAttributes.Subject,
            resource,
            relation);

    private static ControlPlaneAuthorizationCatalogEntry Bootstrap<TRequest>(
        string operation,
        string action,
        string? relation = null) =>
        new(
            operation,
            typeof(TRequest),
            "control_plane_initialization",
            action,
            ControlPlaneAuthorizationClassification.BootstrapHuman,
            EnrollmentPrincipal,
            ControlPlaneResourceAttributes.Status,
            relation);

    private static ControlPlaneAuthorizationCatalogEntry Entry<TRequest>(
        string resourceKind,
        string action,
        ControlPlaneAuthorizationClassification classification,
        ControlPlanePrincipalAttributes principal,
        ControlPlaneResourceAttributes resource,
        string? relation = null) =>
        new(
            typeof(TRequest).FullName ?? typeof(TRequest).Name,
            typeof(TRequest),
            resourceKind,
            action,
            classification,
            principal,
            resource,
            relation);
}
