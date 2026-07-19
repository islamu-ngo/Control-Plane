// ABOUTME: Proves Application ports retain their exact outer-layer registrations and implementations.
// ABOUTME: Characterizes the unused outbox dispatcher as the sole intentionally unregistered port.

using System.Text.RegularExpressions;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Infrastructure;
using Event.ControlPlane.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Event.ControlPlane.Architecture.Tests;

public sealed class Task4ApplicationPortResolutionTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();
    private static readonly Type[] RegisteredPorts =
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
        typeof(IUnitOfWork),
        typeof(IOperationLeaseManager),
        typeof(IAuditWriter),
        typeof(IDeploymentSecretResolver),
        typeof(IEventStackManifestBuilder),
        typeof(IControlPlaneRegistrationEndpoint),
        typeof(ICoolifyClient),
        typeof(IEventManagementClient),
        typeof(IDeploymentBootstrapSecretStore),
        typeof(IConnectorCredentialStore),
        typeof(IMachineCredentialStore),
        typeof(IRegistrationBootstrapSecretStore)
    ];

    [Test]
    public async Task RegisteredPorts_HaveOneOuterImplementationAndResolveFromTheRealGraph()
    {
        string temporaryRoot = Path.Combine(
            Path.GetTempPath(),
            $"event-control-plane-task-4-{Guid.CreateVersion7():N}");

        try
        {
            IConfiguration configuration = BuildConfiguration(temporaryRoot);
            var services = new ServiceCollection();
            services.AddSingleton(configuration);
            services.AddLogging();
            services.AddControlPlanePersistence(configuration);
            services.AddControlPlaneInfrastructure(configuration);

            ServiceDescriptor[] descriptors = services
                .Where(descriptor => RegisteredPorts.Contains(descriptor.ServiceType))
                .ToArray();
            Type[] outerTypes = typeof(PersistenceServicesRegistration).Assembly.GetTypes()
                .Concat(typeof(InfrastructureServicesRegistration).Assembly.GetTypes())
                .Where(type => type is { IsAbstract: false, IsInterface: false })
                .ToArray();

            await Assert.That(RegisteredPorts).Count().IsEqualTo(42);
            await Assert.That(RegisteredPorts.Distinct()).Count().IsEqualTo(42);
            await Assert.That(descriptors).Count().IsEqualTo(42);

            await using ServiceProvider provider = services.BuildServiceProvider(
                new ServiceProviderOptions { ValidateScopes = true });
            using IServiceScope scope = provider.CreateScope();

            foreach (Type port in RegisteredPorts)
            {
                ServiceDescriptor[] registrations = descriptors
                    .Where(descriptor => descriptor.ServiceType == port)
                    .ToArray();
                Type[] implementations = outerTypes
                    .Where(port.IsAssignableFrom)
                    .ToArray();
                object resolved = scope.ServiceProvider.GetRequiredService(port);

                await Assert.That(registrations).Count().IsEqualTo(1);
                await Assert.That(implementations).Count().IsEqualTo(1);
                await Assert.That(resolved.GetType()).IsEqualTo(implementations[0]);
            }
        }
        finally
        {
            if (Directory.Exists(temporaryRoot))
            {
                Directory.Delete(temporaryRoot, recursive: true);
            }
        }
    }

    [Test]
    public async Task OutboxDispatcher_IsTheSoleUnregisteredPortAndHasNoConsumerOrImplementation()
    {
        string temporaryRoot = Path.Combine(
            Path.GetTempPath(),
            $"event-control-plane-task-4-{Guid.CreateVersion7():N}");

        try
        {
            IConfiguration configuration = BuildConfiguration(temporaryRoot);
            var services = new ServiceCollection();
            services.AddControlPlanePersistence(configuration);
            services.AddControlPlaneInfrastructure(configuration);

            Type[] applicationPorts = typeof(IOutboxDispatcher).Assembly
                .GetExportedTypes()
                .Where(type => type.IsInterface
                    && type.Namespace is "Event.ControlPlane.Application.Persistence"
                        or "Event.ControlPlane.Application.Infrastructure"
                        or "Event.ControlPlane.Application.Security")
                .ToArray();
            Type[] unregisteredPorts = applicationPorts
                .Where(port => services.All(descriptor => descriptor.ServiceType != port))
                .ToArray();
            Type[] implementations = typeof(IOutboxDispatcher).Assembly.GetTypes()
                .Concat(typeof(PersistenceServicesRegistration).Assembly.GetTypes())
                .Concat(typeof(InfrastructureServicesRegistration).Assembly.GetTypes())
                .Where(type => type is { IsAbstract: false, IsInterface: false }
                    && typeof(IOutboxDispatcher).IsAssignableFrom(type))
                .ToArray();
            string[] sourceOccurrences = Directory.EnumerateFiles(
                    Path.Combine(RepositoryRoot, "src"),
                    "*.cs",
                    SearchOption.AllDirectories)
                .Where(path => !path.Contains("/obj/", StringComparison.Ordinal)
                    && !path.Contains("/bin/", StringComparison.Ordinal))
                .SelectMany(path => File.ReadLines(path)
                    .Where(line => Regex.IsMatch(line, @"\bIOutboxDispatcher\b"))
                    .Select(line => $"{RelativePath(path)}:{line.Trim()}"))
                .ToArray();

            ServiceDescriptor credentialIntentRegistration = services.Single(
                descriptor => descriptor.ServiceType == typeof(ICredentialFileIntentRepository));

            await Assert.That(applicationPorts).Count().IsEqualTo(44);
            await Assert.That(applicationPorts).Contains(typeof(ICredentialFileIntentRepository));
            await Assert.That(credentialIntentRegistration.Lifetime).IsEqualTo(ServiceLifetime.Scoped);
            await Assert.That(credentialIntentRegistration.ImplementationType?.Name)
                .IsEqualTo("CredentialFileIntentRepository");
            await Assert.That(unregisteredPorts).IsEquivalentTo(new[] { typeof(IOutboxDispatcher) });
            await Assert.That(implementations).IsEmpty();
            await Assert.That(sourceOccurrences).IsEquivalentTo(new[]
            {
                "src/Event.ControlPlane.Application/Persistence/IOutboxDispatcher.cs:public interface IOutboxDispatcher"
            });
        }
        finally
        {
            if (Directory.Exists(temporaryRoot))
            {
                Directory.Delete(temporaryRoot, recursive: true);
            }
        }
    }

    private static IConfiguration BuildConfiguration(string temporaryRoot) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ControlPlaneDb"] =
                    "Host=localhost;Port=5432;Database=control_plane_task_4;Username=task_4;Password=task_4",
                ["CredentialProtection:KeyDirectory"] = Path.Combine(temporaryRoot, "keys"),
                ["CredentialProtection:CredentialDirectory"] = Path.Combine(temporaryRoot, "credentials"),
                ["Svix:AuthToken"] = "task-4-svix-token",
                ["Svix:Endpoint"] = "https://svix.invalid",
                ["Cerbos:Endpoint"] = "http://localhost:3592",
                ["Cerbos:PolicyBundleVersion"] = "task4"
            })
            .Build();

    private static string RelativePath(string path) =>
        Path.GetRelativePath(RepositoryRoot, path).Replace('\\', '/');

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Event.ControlPlane.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new DirectoryNotFoundException("Could not locate Event.ControlPlane.slnx.");
    }
}
