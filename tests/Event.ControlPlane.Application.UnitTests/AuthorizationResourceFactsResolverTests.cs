// ABOUTME: Verifies exact repository-backed resource-fact coverage for the closed authorization catalog.
// ABOUTME: Prevents fabricated workspace facts and missing owner-scoped contributors before Cerbos decisions.

using Event.ControlPlane.Application.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class AuthorizationResourceFactsResolverTests
{
    [Test]
    public async Task Catalog_RequiresOnlyFactsBackedByTheDomainModel()
    {
        string[] resourceAttributes = Enum.GetNames<ControlPlaneResourceAttributes>();
        Type[] expected = ControlPlaneAuthorizationCatalog.Entries
            .Where(entry => entry.RequestType is not null
                && entry.ResourceAttributes != ControlPlaneResourceAttributes.None)
            .Select(entry => entry.RequestType!)
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .ToArray();
        Type[] actual = AuthorizationResourceFactsResolver.SupportedRequestTypes
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .ToArray();

        await Assert.That(resourceAttributes).DoesNotContain("WorkspaceId");
        await Assert.That(actual).IsEquivalentTo(expected);
        await Assert.That(actual.Length).IsEqualTo(actual.Distinct().Count());
    }

    [Test]
    public async Task Application_RegistersOneOpenGenericFactsContributor()
    {
        var services = new ServiceCollection();

        services.AddControlPlaneApplication();

        ServiceDescriptor[] registrations = services
            .Where(descriptor => descriptor.ServiceType == typeof(IAuthorizationResourceFactsContributor<>))
            .ToArray();
        await Assert.That(registrations).HasSingleItem();
        await Assert.That(registrations[0].ImplementationType)
            .IsEqualTo(typeof(CatalogAuthorizationResourceFactsContributor<>));
    }
}
