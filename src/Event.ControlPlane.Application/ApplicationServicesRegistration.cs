// ABOUTME: Registers the private Control Plane Application assembly and its MediatR pipeline.
// ABOUTME: Keeps validators handler-local and orders redacted logging, performance, then authorization.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Behaviors;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Features.Customers;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Features.Evidence;
using Event.ControlPlane.Application.Features.Fleet;
using Event.ControlPlane.Application.Features.InfrastructureConnections;
using Event.ControlPlane.Application.Features.Initialization;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Features.Onboarding;
using Event.ControlPlane.Application.Features.Operators;
using Event.ControlPlane.Application.Features.Partners;
using Event.ControlPlane.Application.Features.Operations;
using Event.ControlPlane.Application.Features.Support;
using Event.ControlPlane.Application.Webhooks;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace Event.ControlPlane.Application;

public static class ApplicationServicesRegistration
{
    public static IServiceCollection AddControlPlaneApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        ControlPlaneAuthorizationCatalog.Validate();
        AuthorizationResourceFactsResolver.ValidateCoverage();

        services.AddMediatR(configuration =>
        {
            configuration.RegisterServicesFromAssemblyContaining<ControlPlaneApplicationAssembly>();
            configuration.AddOpenBehavior(typeof(RequestLoggingBehavior<,>));
            configuration.AddOpenBehavior(typeof(PerformanceBehavior<,>));
            configuration.AddOpenBehavior(typeof(AuthorizationBehavior<,>));
        });
        services.AddScoped<IdempotencyService>();
        services.AddScoped<CredentialFileIntentCoordinator>();
        services.AddScoped<CredentialFileIntentProcessor>();
        services.AddScoped<ICurrentActorEnricher, CurrentActorEnricher>();
        services.AddScoped<AuthorizationResourceFactsResolver>();
        services.AddScoped(
            typeof(IAuthorizationResourceFactsContributor<>),
            typeof(CatalogAuthorizationResourceFactsContributor<>));
        services.AddScoped<ControlPlaneBootstrapService>();
        services.AddScoped<OperatorAdministrationHandler>();
        services.AddScoped<LastOwnerRecoveryService>();
        services.AddScoped<ActivePartnerConnectionAccess>();
        services.AddScoped<ActivePartnerDeploymentAccess>();
        services.AddScoped<ActivePartnerManagedInstanceAccess>();
        services.AddScoped<ControlPlaneCapacityPolicyService>();
        services.AddSingleton<DeploymentSpecificationCanonicalizer>();
        services.AddSingleton<EventDeploymentPreviewBuilder>();
        services.AddSingleton<ClientOnboardingRequestCanonicalizer>();
        services.AddSingleton<ClientOnboardingTenantProvisioning>();
        services.AddScoped<ControlPlaneWebhookPublicationEnqueuer>();
        services.AddScoped<OutboundWebhookPublicationProcessor>();
        services.AddScoped<RegistrationChallengeCleanupProcessor>();
        services.AddScoped<OperationalIncidentReconciler>();
        services.AddScoped<ManagedInstanceLifecycleSafetyEvaluator>();
        services.AddScoped<ProvisioningOperationProcessor>();
        services.AddScoped<SupportGrantCommandHandler>();
        services.AddScoped<SupportGrantUseCommandHandler>();

        return services;
    }
}
