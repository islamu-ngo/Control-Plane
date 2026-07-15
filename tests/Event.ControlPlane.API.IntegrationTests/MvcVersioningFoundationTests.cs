// ABOUTME: Verifies the API-owned MVC versioning registration and explorer options at runtime.
// ABOUTME: Keeps runtime dependency checks in the integration project that already references the API.

using Asp.Versioning;
using Asp.Versioning.ApiExplorer;
using Event.ControlPlane.API.Platform;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class MvcVersioningFoundationTests
{
    [Test]
    public async Task AddControlPlaneApiVersioning_RegistersInitialVersionAndApiExplorerOptions()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddControlPlaneApiVersioning();
        using var provider = services.BuildServiceProvider();

        var versioning = provider.GetRequiredService<IOptions<ApiVersioningOptions>>().Value;
        var explorer = provider.GetRequiredService<IOptions<ApiExplorerOptions>>().Value;

        await Assert.That(versioning.DefaultApiVersion).IsEqualTo(new ApiVersion(0, 1));
        await Assert.That(versioning.AssumeDefaultVersionWhenUnspecified).IsTrue();
        await Assert.That(versioning.ReportApiVersions).IsTrue();
        await Assert.That(explorer.GroupNameFormat).IsEqualTo("'v'VVV");
        await Assert.That(explorer.SubstituteApiVersionInUrl).IsFalse();
        await Assert.That(provider.GetService<IApiVersionDescriptionProvider>()).IsNotNull();
    }
}
