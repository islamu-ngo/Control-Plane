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
        services.AddScoped<IPartnerAccountRepository, PartnerAccountRepository>();
        services.AddScoped<IOperatorAccountRepository, OperatorAccountRepository>();
        services.AddScoped<IControlPlaneInitializationRepository, ControlPlaneInitializationRepository>();
        services.AddScoped<IBootstrapProofRepository, BootstrapProofRepository>();
        services.AddScoped<ICustomerAccountRepository, CustomerAccountRepository>();
        services.AddScoped<IInfrastructureConnectionRepository, InfrastructureConnectionRepository>();
        services.AddScoped<IEventDeploymentRepository, EventDeploymentRepository>();
        services.AddScoped<IEventDeploymentRevisionRepository, EventDeploymentRevisionRepository>();
        services.AddScoped<IManagedEventInstanceRepository, ManagedEventInstanceRepository>();
        services.AddScoped<ICustomerProvisioningProfileRevisionRepository, CustomerProvisioningProfileRevisionRepository>();
        services.AddScoped<IClientOnboardingOrderRepository, ClientOnboardingOrderRepository>();
        services.AddScoped<IClientOnboardingTenantPreviewRepository, ClientOnboardingTenantPreviewRepository>();
        services.AddScoped<IClientOnboardingDedicatedPreviewRepository, ClientOnboardingDedicatedPreviewRepository>();
        services.AddScoped<IManagedTenantBindingRepository, ManagedTenantBindingRepository>();
        services.AddScoped<IPartnerWebhookApplicationRepository, PartnerWebhookApplicationRepository>();
        services.AddScoped<IOutboundWebhookPublicationRepository, OutboundWebhookPublicationRepository>();
        services.AddScoped<IManagedInstanceProviderResourceBindingRepository, ManagedInstanceProviderResourceBindingRepository>();
        services.AddScoped<IProvisioningOperationRepository, ProvisioningOperationRepository>();
        services.AddScoped<IDeploymentProviderResourceRepository, DeploymentProviderResourceRepository>();
        services.AddScoped<IRegistrationChallengeRepository, RegistrationChallengeRepository>();
        services.AddScoped<IMachineCredentialMetadataRepository, MachineCredentialMetadataRepository>();
        services.AddScoped<ISupportGrantRepository, SupportGrantRepository>();
        services.AddScoped<AuditEntryRepository>();
        services.AddScoped<IAuditEntryRepository>(ResolveAuditEntryRepository);
        services.AddScoped<ICommercialAttributionRepository, CommercialAttributionRepository>();
        services.AddScoped<IOutboxRepository, OutboxRepository>();
        services.AddScoped<IIdempotencyRepository, IdempotencyRepository>();
        services.AddScoped<ICredentialFileIntentRepository, CredentialFileIntentRepository>();
        services.AddScoped<IInstanceSnapshotRepository, InstanceSnapshotRepository>();
        services.AddScoped<IBackupSnapshotRepository, BackupSnapshotRepository>();
        services.AddScoped<IProviderReconciliationSnapshotRepository, ProviderReconciliationSnapshotRepository>();
        services.AddScoped<IIncidentRepository, IncidentRepository>();
        services.AddScoped<IAuditWriter>(ResolveAuditEntryRepository);
        services.AddScoped<IUnitOfWork, ControlPlaneUnitOfWork>();
        services.AddScoped<IOperationLeaseManager, OperationLeaseManager>();

        return services;
    }

    private static AuditEntryRepository ResolveAuditEntryRepository(IServiceProvider serviceProvider) =>
        serviceProvider.GetRequiredService<AuditEntryRepository>();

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
