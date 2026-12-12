// ABOUTME: Registers the private Control Plane Application assembly and its MediatR pipeline.
// ABOUTME: Keeps validators handler-local and orders redacted logging, performance, then authorization.

using ControlPlane.Application.Abstractions;
using ControlPlane.Application.Behaviors;
using ControlPlane.Application.Authorization;
using ControlPlane.Application.Features.Customers;
using ControlPlane.Application.Features.Deployments;
using ControlPlane.Application.Features.Evidence;
using ControlPlane.Application.Features.Fleet;
using ControlPlane.Application.Features.InfrastructureConnections;
using ControlPlane.Application.Features.Initialization;
using ControlPlane.Application.Features.ManagedInstances;
using ControlPlane.Application.Features.Onboarding;
using ControlPlane.Application.Features.Operators;
using ControlPlane.Application.Features.Partners;
using ControlPlane.Application.Features.Operations;
using ControlPlane.Application.Features.Support;
using ControlPlane.Application.Webhooks;
using ControlPlane.Application.Persistence;
using ControlPlane.Application.Security;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace ControlPlane.Application;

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
