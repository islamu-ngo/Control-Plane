// ABOUTME: Registers the private Control Plane Application assembly and its MediatR pipeline.
// ABOUTME: Keeps validators handler-local and orders redacted logging, performance, then authorization.

using Event.ControlPlane.Application.Behaviors;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Features.Customers;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Features.Evidence;
using Event.ControlPlane.Application.Features.Fleet;
using Event.ControlPlane.Application.Features.InfrastructureConnections;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Features.Onboarding;
using Event.ControlPlane.Application.Features.Partners;
using Event.ControlPlane.Application.Features.Operations;
using Event.ControlPlane.Application.Features.Support;
using Event.ControlPlane.Application.Persistence;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace Event.ControlPlane.Application;

public static class ApplicationServicesRegistration
{
    public static IServiceCollection AddControlPlaneApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddMediatR(configuration =>
        {
            configuration.RegisterServicesFromAssemblyContaining<ControlPlaneApplicationAssembly>();
            configuration.AddOpenBehavior(typeof(RequestLoggingBehavior<,>));
            configuration.AddOpenBehavior(typeof(PerformanceBehavior<,>));
            configuration.AddOpenBehavior(typeof(AuthorizationBehavior<,>));
        });
        services.AddScoped<IdempotencyService>();
        services.AddScoped<ActivePartnerConnectionAccess>();
        services.AddScoped<ActivePartnerDeploymentAccess>();
        services.AddScoped<ActivePartnerManagedInstanceAccess>();
        services.AddScoped<ControlPlaneCapacityPolicyService>();
        services.AddSingleton<DeploymentSpecificationCanonicalizer>();
        services.AddSingleton<EventDeploymentPreviewBuilder>();
        services.AddSingleton<ClientOnboardingRequestCanonicalizer>();
        services.AddSingleton<ClientOnboardingTenantProvisioning>();
        services.AddScoped<ClientOnboardingCallbackEnqueuer>();
        services.AddScoped<ClientOnboardingCallbackDeliveryProcessor>();
        services.AddScoped<RegistrationChallengeCleanupProcessor>();
        services.AddScoped<OperationalIncidentReconciler>();
        services.AddScoped<ManagedInstanceLifecycleSafetyEvaluator>();
        services.AddScoped<ProvisioningOperationProcessor>();
        services.AddScoped<SupportGrantCommandHandler>();
        services.AddScoped<SupportGrantUseCommandHandler>();
        services.AddScoped<
            IRequestAuthorizer<BootstrapPartnerAccountCommand>,
            HumanOperatorRequestAuthorizer<BootstrapPartnerAccountCommand>>();
        services.AddScoped<
            IRequestAuthorizer<GetCurrentPartnerAccountQuery>,
            HumanOperatorRequestAuthorizer<GetCurrentPartnerAccountQuery>>();
        services.AddScoped<
            IRequestAuthorizer<GetPartnerAccountContextQuery>,
            HumanOperatorRequestAuthorizer<GetPartnerAccountContextQuery>>();
        services.AddScoped<
            IRequestAuthorizer<UpdateControlPlaneCapacityPolicyCommand>,
            HumanOperatorRequestAuthorizer<UpdateControlPlaneCapacityPolicyCommand>>();
        services.AddScoped<
            IRequestAuthorizer<CreateCustomerAccountCommand>,
            HumanOperatorRequestAuthorizer<CreateCustomerAccountCommand>>();
        services.AddScoped<
            IRequestAuthorizer<UpdateCustomerAccountCommand>,
            HumanOperatorRequestAuthorizer<UpdateCustomerAccountCommand>>();
        services.AddScoped<
            IRequestAuthorizer<ArchiveCustomerAccountCommand>,
            HumanOperatorRequestAuthorizer<ArchiveCustomerAccountCommand>>();
        services.AddScoped<
            IRequestAuthorizer<RestoreCustomerAccountCommand>,
            HumanOperatorRequestAuthorizer<RestoreCustomerAccountCommand>>();
        services.AddScoped<
            IRequestAuthorizer<CreatePartnerCustomerAccountCommand>,
            PartnerMachineRequestAuthorizer<CreatePartnerCustomerAccountCommand>>();
        services.AddScoped<
            IRequestAuthorizer<GetCustomerAccountQuery>,
            HumanOperatorRequestAuthorizer<GetCustomerAccountQuery>>();
        services.AddScoped<
            IRequestAuthorizer<GetCustomerOperationsSummaryQuery>,
            HumanOperatorRequestAuthorizer<GetCustomerOperationsSummaryQuery>>();
        services.AddScoped<
            IRequestAuthorizer<ListCustomerAccountsQuery>,
            HumanOperatorRequestAuthorizer<ListCustomerAccountsQuery>>();
        services.AddScoped<
            IRequestAuthorizer<GetFleetOperationsQuery>,
            HumanOperatorRequestAuthorizer<GetFleetOperationsQuery>>();
        services.AddScoped<
            IRequestAuthorizer<ExportOperationalEvidenceQuery>,
            HumanOperatorRequestAuthorizer<ExportOperationalEvidenceQuery>>();
        services.AddScoped<
            IRequestAuthorizer<CreateCustomerProvisioningProfileCommand>,
            HumanOperatorRequestAuthorizer<CreateCustomerProvisioningProfileCommand>>();
        services.AddScoped<
            IRequestAuthorizer<CloneCustomerProvisioningProfileCommand>,
            HumanOperatorRequestAuthorizer<CloneCustomerProvisioningProfileCommand>>();
        services.AddScoped<
            IRequestAuthorizer<ApproveCustomerProvisioningProfileCommand>,
            HumanOperatorRequestAuthorizer<ApproveCustomerProvisioningProfileCommand>>();
        services.AddScoped<
            IRequestAuthorizer<GetCustomerProvisioningProfileQuery>,
            HumanOperatorRequestAuthorizer<GetCustomerProvisioningProfileQuery>>();
        services.AddScoped<
            IRequestAuthorizer<ListCustomerProvisioningProfilesQuery>,
            HumanOperatorRequestAuthorizer<ListCustomerProvisioningProfilesQuery>>();
        services.AddScoped<
            IRequestAuthorizer<PreviewClientOnboardingCommand>,
            PartnerMachineRequestAuthorizer<PreviewClientOnboardingCommand>>();
        services.AddScoped<
            IRequestAuthorizer<CreateClientOnboardingCommand>,
            PartnerMachineRequestAuthorizer<CreateClientOnboardingCommand>>();
        services.AddScoped<
            IRequestAuthorizer<GetClientOnboardingOrderQuery>,
            PartnerMachineRequestAuthorizer<GetClientOnboardingOrderQuery>>();
        services.AddScoped<
            IRequestAuthorizer<GetClientOnboardingEventsQuery>,
            PartnerMachineRequestAuthorizer<GetClientOnboardingEventsQuery>>();
        services.AddScoped<
            IRequestAuthorizer<GetClientOnboardingOperationQuery>,
            PartnerMachineRequestAuthorizer<GetClientOnboardingOperationQuery>>();
        services.AddScoped<
            IRequestAuthorizer<GetManagedTenantBindingQuery>,
            PartnerMachineRequestAuthorizer<GetManagedTenantBindingQuery>>();
        services.AddScoped<
            IRequestAuthorizer<ApproveClientOnboardingCommand>,
            PartnerMachineRequestAuthorizer<ApproveClientOnboardingCommand>>();
        services.AddScoped<
            IRequestAuthorizer<ExecuteClientOnboardingCommand>,
            PartnerMachineRequestAuthorizer<ExecuteClientOnboardingCommand>>();
        services.AddScoped<
            IRequestAuthorizer<CancelClientOnboardingCommand>,
            PartnerMachineRequestAuthorizer<CancelClientOnboardingCommand>>();
        services.AddScoped<
            IRequestAuthorizer<RetryClientOnboardingCommand>,
            PartnerMachineRequestAuthorizer<RetryClientOnboardingCommand>>();
        services.AddScoped<
            IRequestAuthorizer<CreateCallbackSubscriptionCommand>,
            PartnerMachineRequestAuthorizer<CreateCallbackSubscriptionCommand>>();
        services.AddScoped<
            IRequestAuthorizer<GetCallbackSubscriptionQuery>,
            PartnerMachineRequestAuthorizer<GetCallbackSubscriptionQuery>>();
        services.AddScoped<
            IRequestAuthorizer<ListCallbackSubscriptionsQuery>,
            PartnerMachineRequestAuthorizer<ListCallbackSubscriptionsQuery>>();
        services.AddScoped<
            IRequestAuthorizer<RotateCallbackSubscriptionCommand>,
            PartnerMachineRequestAuthorizer<RotateCallbackSubscriptionCommand>>();
        services.AddScoped<
            IRequestAuthorizer<RevokeCallbackSubscriptionCommand>,
            PartnerMachineRequestAuthorizer<RevokeCallbackSubscriptionCommand>>();
        services.AddScoped<
            IRequestAuthorizer<GetClientOnboardingCallbackDeliveryQuery>,
            PartnerMachineRequestAuthorizer<GetClientOnboardingCallbackDeliveryQuery>>();
        services.AddScoped<
            IRequestAuthorizer<ListClientOnboardingCallbackDeliveriesQuery>,
            PartnerMachineRequestAuthorizer<ListClientOnboardingCallbackDeliveriesQuery>>();
        services.AddScoped<
            IRequestAuthorizer<CreateEventDeploymentPreviewCommand>,
            HumanOperatorRequestAuthorizer<CreateEventDeploymentPreviewCommand>>();
        services.AddScoped<
            IRequestAuthorizer<UpdateEventDeploymentPreviewCommand>,
            HumanOperatorRequestAuthorizer<UpdateEventDeploymentPreviewCommand>>();
        services.AddScoped<
            IRequestAuthorizer<ApproveEventDeploymentRevisionCommand>,
            HumanOperatorRequestAuthorizer<ApproveEventDeploymentRevisionCommand>>();
        services.AddScoped<
            IRequestAuthorizer<GetEventDeploymentQuery>,
            HumanOperatorRequestAuthorizer<GetEventDeploymentQuery>>();
        services.AddScoped<
            IRequestAuthorizer<GetEventDeploymentRevisionQuery>,
            HumanOperatorRequestAuthorizer<GetEventDeploymentRevisionQuery>>();
        services.AddScoped<
            IRequestAuthorizer<GetLatestEventDeploymentRevisionQuery>,
            HumanOperatorRequestAuthorizer<GetLatestEventDeploymentRevisionQuery>>();
        services.AddScoped<
            IRequestAuthorizer<ProvisionApprovedRevisionCommand>,
            HumanOperatorRequestAuthorizer<ProvisionApprovedRevisionCommand>>();
        services.AddScoped<
            IRequestAuthorizer<GetProvisioningOperationQuery>,
            HumanOperatorRequestAuthorizer<GetProvisioningOperationQuery>>();
        services.AddScoped<
            IRequestAuthorizer<RequestProvisioningOperationCancellationCommand>,
            HumanOperatorRequestAuthorizer<RequestProvisioningOperationCancellationCommand>>();
        services.AddScoped<
            IRequestAuthorizer<ListEventDeploymentsQuery>,
            HumanOperatorRequestAuthorizer<ListEventDeploymentsQuery>>();
        services.AddScoped<
            IRequestAuthorizer<AdoptExistingEventInstanceCommand>,
            HumanOperatorRequestAuthorizer<AdoptExistingEventInstanceCommand>>();
        services.AddScoped<
            IRequestAuthorizer<GetManagedEventInstanceQuery>,
            HumanOperatorRequestAuthorizer<GetManagedEventInstanceQuery>>();
        services.AddScoped<
            IRequestAuthorizer<ListManagedEventInstancesQuery>,
            HumanOperatorRequestAuthorizer<ListManagedEventInstancesQuery>>();
        services.AddScoped<
            IRequestAuthorizer<BindExistingCoolifyResourcesCommand>,
            HumanOperatorRequestAuthorizer<BindExistingCoolifyResourcesCommand>>();
        services.AddScoped<
            IRequestAuthorizer<IssueManagedInstanceRegistrationChallengeCommand>,
            HumanOperatorRequestAuthorizer<IssueManagedInstanceRegistrationChallengeCommand>>();
        services.AddScoped<
            IRequestAuthorizer<RefreshManagedEventInstanceStatusCommand>,
            HumanOperatorRequestAuthorizer<RefreshManagedEventInstanceStatusCommand>>();
        services.AddScoped<
            IRequestAuthorizer<RestartManagedEventInstanceCommand>,
            HumanOperatorRequestAuthorizer<RestartManagedEventInstanceCommand>>();
        services.AddScoped<
            IRequestAuthorizer<RedeployManagedEventInstanceCommand>,
            HumanOperatorRequestAuthorizer<RedeployManagedEventInstanceCommand>>();
        services.AddScoped<
            IRequestAuthorizer<ReconcileManagedInstanceProviderCommand>,
            HumanOperatorRequestAuthorizer<ReconcileManagedInstanceProviderCommand>>();
        services.AddScoped<
            IRequestAuthorizer<GetProviderReconciliationHistoryQuery>,
            HumanOperatorRequestAuthorizer<GetProviderReconciliationHistoryQuery>>();
        services.AddScoped<
            IRequestAuthorizer<CreateSupportGrantCommand>,
            HumanOperatorRequestAuthorizer<CreateSupportGrantCommand>>();
        services.AddScoped<
            IRequestAuthorizer<GetSupportGrantQuery>,
            HumanOperatorRequestAuthorizer<GetSupportGrantQuery>>();
        services.AddScoped<
            IRequestAuthorizer<ListSupportGrantsQuery>,
            HumanOperatorRequestAuthorizer<ListSupportGrantsQuery>>();
        services.AddScoped<
            IRequestAuthorizer<RevokeSupportGrantCommand>,
            HumanOperatorRequestAuthorizer<RevokeSupportGrantCommand>>();
        services.AddScoped<
            IRequestAuthorizer<AuthorizeSupportGrantInstanceActionCommand>,
            HumanOperatorRequestAuthorizer<AuthorizeSupportGrantInstanceActionCommand>>();
        services.AddScoped<
            IRequestAuthorizer<AuthorizeSupportGrantOperationReadCommand>,
            HumanOperatorRequestAuthorizer<AuthorizeSupportGrantOperationReadCommand>>();
        services.AddScoped<
            IRequestAuthorizer<CreateCoolifyConnectionCommand>,
            HumanOperatorRequestAuthorizer<CreateCoolifyConnectionCommand>>();
        services.AddScoped<
            IRequestAuthorizer<ValidateCoolifyConnectionCommand>,
            HumanOperatorRequestAuthorizer<ValidateCoolifyConnectionCommand>>();
        services.AddScoped<
            IRequestAuthorizer<RotateCoolifyCredentialCommand>,
            HumanOperatorRequestAuthorizer<RotateCoolifyCredentialCommand>>();
        services.AddScoped<
            IRequestAuthorizer<DisableCoolifyConnectionCommand>,
            HumanOperatorRequestAuthorizer<DisableCoolifyConnectionCommand>>();
        services.AddScoped<
            IRequestAuthorizer<RevokeCoolifyConnectionCommand>,
            HumanOperatorRequestAuthorizer<RevokeCoolifyConnectionCommand>>();
        services.AddScoped<
            IRequestAuthorizer<GetCoolifyConnectionQuery>,
            HumanOperatorRequestAuthorizer<GetCoolifyConnectionQuery>>();
        services.AddScoped<
            IRequestAuthorizer<ListInfrastructureConnectionsQuery>,
            HumanOperatorRequestAuthorizer<ListInfrastructureConnectionsQuery>>();
        services.AddScoped<
            IRequestAuthorizer<ListCoolifyProjectsQuery>,
            HumanOperatorRequestAuthorizer<ListCoolifyProjectsQuery>>();
        services.AddScoped<
            IRequestAuthorizer<ListCoolifyEnvironmentsQuery>,
            HumanOperatorRequestAuthorizer<ListCoolifyEnvironmentsQuery>>();
        services.AddScoped<
            IRequestAuthorizer<ListCoolifyServicesQuery>,
            HumanOperatorRequestAuthorizer<ListCoolifyServicesQuery>>();
        services.AddScoped<
            IRequestAuthorizer<ListCoolifyRunningDeploymentsQuery>,
            HumanOperatorRequestAuthorizer<ListCoolifyRunningDeploymentsQuery>>();
        services.AddScoped<
            IRequestAuthorizer<ListCoolifyServersQuery>,
            HumanOperatorRequestAuthorizer<ListCoolifyServersQuery>>();

        return services;
    }
}
