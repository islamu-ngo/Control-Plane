// ABOUTME: Registers host-neutral services required by the shared Event control-plane client library.
// ABOUTME: Provides a single DI entry point for embedded and separate Blazor hosts.

using Event.ControlPlane.Client.Routing;
using Event.ControlPlane.Client.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Event.ControlPlane.Client.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddEventControlPlaneClient(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IControlPlaneRouteCatalog, ControlPlaneRouteCatalog>();
        services.TryAddScoped<UnconfiguredFleetClient>();
        services.TryAddScoped<IControlPlanePartnerService>(provider =>
            provider.GetRequiredService<UnconfiguredFleetClient>());
        services.TryAddScoped<IControlPlaneCustomerService>(provider =>
            provider.GetRequiredService<UnconfiguredFleetClient>());
        services.TryAddScoped<IControlPlaneInfrastructureService>(provider =>
            provider.GetRequiredService<UnconfiguredFleetClient>());
        services.TryAddScoped<IControlPlaneDeploymentService>(provider =>
            provider.GetRequiredService<UnconfiguredFleetClient>());
        services.TryAddScoped<IControlPlaneManagedInstanceService>(provider =>
            provider.GetRequiredService<UnconfiguredFleetClient>());
        services.TryAddScoped<IControlPlaneFleetOperationsService>(provider =>
            provider.GetRequiredService<UnconfiguredFleetClient>());
        services.TryAddScoped<IControlPlaneWebhookPublicationService>(provider =>
            provider.GetRequiredService<UnconfiguredFleetClient>());
        return services;
    }

}
