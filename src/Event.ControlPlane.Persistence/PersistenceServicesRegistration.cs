// ABOUTME: Registers the pooled Control Plane PostgreSQL context and factory.
// ABOUTME: Uses bounded retries and timeouts while keeping sensitive-data logging disabled.

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Persistence.Migrations;
using Event.ControlPlane.Persistence.Repositories;

namespace Event.ControlPlane.Persistence;

public static class PersistenceServicesRegistration
{
    private const int CommandTimeoutSeconds = 30;

    public static IServiceCollection AddControlPlanePersistence(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("ControlPlaneDb")
            ?? throw new InvalidOperationException(
                "ConnectionStrings:ControlPlaneDb must be configured.");

        services.AddPooledDbContextFactory<ControlPlaneDbContext>(options =>
            ConfigureDatabase(options, connectionString));
        services.AddSingleton(new ControlPlaneExclusiveOperationLock(connectionString));
        services.AddScoped(serviceProvider =>
            serviceProvider.GetRequiredService<IDbContextFactory<ControlPlaneDbContext>>().CreateDbContext());
        services.AddScoped<ControlPlaneRepositories>();
        services.AddScoped<IPartnerAccountRepository>(ResolveRepositories);
        services.AddScoped<IOperatorAccountRepository>(ResolveRepositories);
        services.AddScoped<IControlPlaneInitializationRepository>(ResolveRepositories);
        services.AddScoped<IBootstrapProofRepository>(ResolveRepositories);
        services.AddScoped<ICustomerAccountRepository>(ResolveRepositories);
        services.AddScoped<IInfrastructureConnectionRepository>(ResolveRepositories);
        services.AddScoped<IEventDeploymentRepository>(ResolveRepositories);
        services.AddScoped<IEventDeploymentRevisionRepository>(ResolveRepositories);
        services.AddScoped<IManagedEventInstanceRepository>(ResolveRepositories);
        services.AddScoped<ICustomerProvisioningProfileRevisionRepository>(ResolveRepositories);
        services.AddScoped<IClientOnboardingOrderRepository>(ResolveRepositories);
        services.AddScoped<IClientOnboardingTenantPreviewRepository>(ResolveRepositories);
        services.AddScoped<IClientOnboardingDedicatedPreviewRepository>(ResolveRepositories);
        services.AddScoped<IManagedTenantBindingRepository>(ResolveRepositories);
        services.AddScoped<IPartnerWebhookApplicationRepository>(ResolveRepositories);
        services.AddScoped<IOutboundWebhookPublicationRepository>(ResolveRepositories);
        services.AddScoped<IManagedInstanceProviderResourceBindingRepository>(ResolveRepositories);
        services.AddScoped<IProvisioningOperationRepository>(ResolveRepositories);
        services.AddScoped<IDeploymentProviderResourceRepository>(ResolveRepositories);
        services.AddScoped<IRegistrationChallengeRepository>(ResolveRepositories);
        services.AddScoped<IMachineCredentialMetadataRepository>(ResolveRepositories);
        services.AddScoped<ISupportGrantRepository>(ResolveRepositories);
        services.AddScoped<IAuditEntryRepository>(ResolveRepositories);
        services.AddScoped<ICommercialAttributionRepository>(ResolveRepositories);
        services.AddScoped<IOutboxRepository>(ResolveRepositories);
        services.AddScoped<IIdempotencyRepository>(ResolveRepositories);
        services.AddScoped<IInstanceSnapshotRepository>(ResolveRepositories);
        services.AddScoped<IBackupSnapshotRepository>(ResolveRepositories);
        services.AddScoped<IProviderReconciliationSnapshotRepository>(ResolveRepositories);
        services.AddScoped<IIncidentRepository>(ResolveRepositories);
        services.AddScoped<IAuditWriter>(ResolveRepositories);
        services.AddScoped<IUnitOfWork, ControlPlaneUnitOfWork>();
        services.AddScoped<IOperationLeaseManager, OperationLeaseManager>();

        return services;
    }

    private static ControlPlaneRepositories ResolveRepositories(IServiceProvider serviceProvider) =>
        serviceProvider.GetRequiredService<ControlPlaneRepositories>();

    internal static void ConfigureDatabase(
        DbContextOptionsBuilder options,
        string connectionString)
    {
        options
            .UseNpgsql(
                connectionString,
                npgsql =>
                {
                    npgsql.CommandTimeout(CommandTimeoutSeconds);
                    npgsql.EnableRetryOnFailure(
                        maxRetryCount: 3,
                        maxRetryDelay: TimeSpan.FromSeconds(5),
                        errorCodesToAdd: null);
                })
            .ReplaceService<IMigrationsSqlGenerator, ControlPlaneMigrationsSqlGenerator>()
            .UseSnakeCaseNamingConvention()
            .EnableDetailedErrors(false)
            .EnableSensitiveDataLogging(false);
    }
}
