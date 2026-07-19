// ABOUTME: Verifies Task 4 preserves Application DI ordering and inward-only project references.
// ABOUTME: Exercises an isolated invalid project fixture so the outer-reference guard proves rejection.

using System.Xml.Linq;
using Event.ControlPlane.Application.Behaviors;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class Task4ApplicationPortStructureTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();
    private static readonly HashSet<string> OuterAssemblyNames =
    [
        "Event.ControlPlane.API",
        "Event.ControlPlane.Blazor",
        "Event.ControlPlane.Infrastructure",
        "Event.ControlPlane.Persistence"
    ];
    private static readonly Type[] ExpectedPorts =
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
        typeof(IOutboxDispatcher),
        typeof(IAuditWriter),
        typeof(IDeploymentSecretResolver),
        typeof(IEventStackManifestBuilder),
        typeof(IControlPlaneRegistrationEndpoint),
        typeof(ICoolifyClient),
        typeof(IEventManagementClient),
        typeof(IDeploymentBootstrapSecretStore),
        typeof(IConnectorCredentialStore),
        typeof(IMachineCredentialStore),
        typeof(IRegistrationBootstrapSecretStore),
        typeof(ICredentialFileIntentRepository)
    ];

    [Test]
    public async Task PreExistingPortInventory_RemainsPublicAndApplicationOwnsNoAdapters()
    {
        var services = new ServiceCollection();
        services.AddControlPlaneApplication();
        Type applicationAssemblyMarker = typeof(ApplicationServicesRegistration);
        Type[] actualPorts = applicationAssemblyMarker.Assembly
            .GetExportedTypes()
            .Where(type => type.IsInterface
                && type.Namespace is "Event.ControlPlane.Application.Persistence"
                    or "Event.ControlPlane.Application.Infrastructure"
                    or "Event.ControlPlane.Application.Security")
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .ToArray();
        Type[] applicationAdapters = applicationAssemblyMarker.Assembly
            .GetTypes()
            .Where(type => type is { IsAbstract: false, IsInterface: false }
                && ExpectedPorts.Any(port => port.IsAssignableFrom(type)))
            .ToArray();
        ServiceDescriptor[] portRegistrations = services
            .Where(descriptor => ExpectedPorts.Contains(descriptor.ServiceType))
            .ToArray();

        await Assert.That(ExpectedPorts).Count().IsEqualTo(44);
        await Assert.That(ExpectedPorts.Distinct()).Count().IsEqualTo(44);
        await Assert.That(ExpectedPorts.All(type => type is { IsInterface: true, IsPublic: true })).IsTrue();
        await Assert.That(actualPorts).IsEquivalentTo(ExpectedPorts);
        await Assert.That(applicationAdapters).IsEmpty();
        await Assert.That(portRegistrations).IsEmpty();
    }

    [Test]
    public async Task ApplicationRegistration_PreservesPipelineOrder()
    {
        var services = new ServiceCollection();

        services.AddControlPlaneApplication();

        Type?[] behaviors = services
            .Where(descriptor => descriptor.ServiceType == typeof(IPipelineBehavior<,>))
            .Select(descriptor => descriptor.ImplementationType)
            .ToArray();

        await Assert.That(behaviors).IsEquivalentTo(new Type?[]
        {
            typeof(RequestLoggingBehavior<,>),
            typeof(PerformanceBehavior<,>),
            typeof(AuthorizationBehavior<,>)
        });
        await Assert.That(behaviors).Count().IsEqualTo(3);
        await Assert.That(behaviors[0]).IsEqualTo(typeof(RequestLoggingBehavior<,>));
        await Assert.That(behaviors[1]).IsEqualTo(typeof(PerformanceBehavior<,>));
        await Assert.That(behaviors[2]).IsEqualTo(typeof(AuthorizationBehavior<,>));
    }

    [Test]
    public async Task ApplicationProject_HasNoOuterLayerReferences()
    {
        string project = Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Application/Event.ControlPlane.Application.csproj");
        string[] projectReferences = FindOuterProjectReferences(project);
        string[] assemblyReferences = typeof(ApplicationServicesRegistration).Assembly
            .GetReferencedAssemblies()
            .Select(reference => reference.Name)
            .Where(name => name is not null && OuterAssemblyNames.Contains(name))
            .Select(name => name!)
            .Order(StringComparer.Ordinal)
            .ToArray();

        await Assert.That(projectReferences).IsEmpty();
        await Assert.That(assemblyReferences).IsEmpty();
    }

    [Test]
    public async Task OuterLayerReferenceFixture_IsRejected()
    {
        string fixture = Path.Combine(
            RepositoryRoot,
            "tests/Event.ControlPlane.Application.UnitTests/Fixtures/task-4-application-outer-reference.invalid.csproj");

        string[] projectReferences = FindOuterProjectReferences(fixture);

        await Assert.That(projectReferences)
            .IsEquivalentTo(new[] { "Event.ControlPlane.Infrastructure" });
    }

    private static string[] FindOuterProjectReferences(string projectFile) =>
        XDocument.Load(projectFile)
            .Descendants("ProjectReference")
            .Select(reference => reference.Attribute("Include")?.Value)
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => Path.GetFileNameWithoutExtension(path!))
            .Where(OuterAssemblyNames.Contains)
            .Order(StringComparer.Ordinal)
            .ToArray();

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
