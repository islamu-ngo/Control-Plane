// ABOUTME: Guards Task 7 focused repository ownership and exact dependency-injection registration.
// ABOUTME: Reuses the real persistence graph and proves an omitted repository port is rejected.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;

namespace Event.ControlPlane.Persistence.IntegrationTests;

public sealed class Task7RepositoryRegistrationTests
{
    private static readonly IReadOnlyList<Type> RepositoryPorts =
    [
        typeof(IPartnerAccountRepository),
        typeof(IOperatorAccountRepository),
        typeof(IControlPlaneInitializationRepository),
        typeof(IBootstrapProofRepository),
        typeof(ICustomerAccountRepository),
        typeof(IInfrastructureConnectionRepository),
        typeof(IEventDeploymentRepository),
        typeof(IEventDeploymentRevisionRepository),
        typeof(IManagedEventInstanceRepository),
        typeof(ICustomerProvisioningProfileRevisionRepository),
        typeof(IClientOnboardingOrderRepository),
        typeof(IClientOnboardingTenantPreviewRepository),
        typeof(IClientOnboardingDedicatedPreviewRepository),
        typeof(IManagedTenantBindingRepository),
        typeof(IPartnerWebhookApplicationRepository),
        typeof(IOutboundWebhookPublicationRepository),
        typeof(IManagedInstanceProviderResourceBindingRepository),
        typeof(IProvisioningOperationRepository),
        typeof(IDeploymentProviderResourceRepository),
        typeof(IRegistrationChallengeRepository),
        typeof(IMachineCredentialMetadataRepository),
        typeof(ISupportGrantRepository),
        typeof(IAuditEntryRepository),
        typeof(ICommercialAttributionRepository),
        typeof(IOutboxRepository),
        typeof(IIdempotencyRepository),
        typeof(IInstanceSnapshotRepository),
        typeof(IBackupSnapshotRepository),
        typeof(IProviderReconciliationSnapshotRepository),
        typeof(IIncidentRepository),
        typeof(IAuditWriter)
    ];

    [Test]
    public async Task RepositoryPorts_HaveFocusedImplementationsAndExactRegistrations()
    {
        var services = CreateServices();

        ValidateRepositoryGraph(services, requireFocusedImplementations: true);

        await Assert.That(RepositoryPorts).Count().IsEqualTo(31);
    }

    [Test]
    public async Task RegistrationAudit_RejectsAnOmittedRepositoryPort()
    {
        var services = CreateServices();
        var incidentRegistration = services.Single(
            descriptor => descriptor.ServiceType == typeof(IIncidentRepository));
        services.Remove(incidentRegistration);

        var exception = Assert.Throws<InvalidOperationException>(
            () => ValidateRepositoryGraph(services, requireFocusedImplementations: false));

        await Assert.That(exception.Message).Contains(nameof(IIncidentRepository));
    }

    private static ServiceCollection CreateServices()
    {
        var configuration = new TestConfiguration(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:ControlPlaneDb"] =
                    "Host=127.0.0.1;Database=task7;Username=task7;Password=task7"
            });
        var services = new ServiceCollection();
        services.AddControlPlanePersistence(configuration);
        return services;
    }

    private static void ValidateRepositoryGraph(
        IServiceCollection services,
        bool requireFocusedImplementations)
    {
        using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true });
        using var scope = provider.CreateScope();
        var persistenceAssembly = typeof(PersistenceServicesRegistration).Assembly;

        foreach (var port in RepositoryPorts)
        {
            var descriptors = services.Where(descriptor => descriptor.ServiceType == port).ToArray();
            if (descriptors.Length != 1)
            {
                throw new InvalidOperationException(
                    $"{port.Name} must have exactly one registration; found {descriptors.Length}.");
            }

            var implementations = persistenceAssembly.GetTypes()
                .Where(type => type is { IsClass: true, IsAbstract: false }
                    && port.IsAssignableFrom(type))
                .ToArray();
            if (implementations.Length != 1)
            {
                throw new InvalidOperationException(
                    $"{port.Name} must have exactly one implementation; found {implementations.Length}.");
            }

            var implementation = implementations[0];
            var resolved = scope.ServiceProvider.GetRequiredService(port);
            if (resolved.GetType() != implementation)
            {
                throw new InvalidOperationException(
                    $"{port.Name} resolves {resolved.GetType().Name}, not {implementation.Name}.");
            }

            if (!requireFocusedImplementations)
            {
                continue;
            }

            var expectedName = port == typeof(IAuditWriter)
                ? "AuditEntryRepository"
                : port.Name[1..];
            if (!string.Equals(implementation.Name, expectedName, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"{port.Name} must be implemented by {expectedName}, not {implementation.Name}.");
            }

            var ownedPorts = RepositoryPorts.Where(candidate => candidate.IsAssignableFrom(implementation)).ToArray();
            var expectedPortCount = implementation.Name == "AuditEntryRepository" ? 2 : 1;
            if (ownedPorts.Length != expectedPortCount)
            {
                throw new InvalidOperationException(
                    $"{implementation.Name} owns {ownedPorts.Length} repository ports; expected {expectedPortCount}.");
            }
        }
    }

    private sealed class TestConfiguration(
        IReadOnlyDictionary<string, string?> values,
        string path = "") : IConfigurationSection
    {
        public string Key => Path.Split(':').LastOrDefault() ?? string.Empty;

        public string Path { get; } = path;

        public string? Value
        {
            get => values.GetValueOrDefault(Path);
            set => throw new NotSupportedException();
        }

        public string? this[string key]
        {
            get => values.GetValueOrDefault(ChildPath(key));
            set => throw new NotSupportedException();
        }

        public IEnumerable<IConfigurationSection> GetChildren() => [];

        public IChangeToken GetReloadToken() =>
            new CancellationChangeToken(CancellationToken.None);

        public IConfigurationSection GetSection(string key) =>
            new TestConfiguration(values, ChildPath(key));

        private string ChildPath(string key) =>
            string.IsNullOrEmpty(Path) ? key : $"{Path}:{key}";
    }
}
