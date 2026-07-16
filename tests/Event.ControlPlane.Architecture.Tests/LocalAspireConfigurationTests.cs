// ABOUTME: Guards collision-free local Aspire endpoints and shared Infisical bootstrap wiring.
// ABOUTME: Keeps both local AppHosts independently launchable without starting them in this test.

using System.Text.Json;
using System.Xml.Linq;

namespace Event.ControlPlane.Architecture.Tests;

public sealed class LocalAspireConfigurationTests
{
    private const string SharedUserSecretsId = "event-shared-secrets";

    [Test]
    public async Task ControlPlaneHosts_UseDistinctAspirePortsAndSharedInfisicalBootstrap()
    {
        string root = FindRepositoryRoot();
        string launchSettingsPath = Path.Combine(
            root,
            "src",
            "Event.ControlPlane.AppHost",
            "Properties",
            "launchSettings.json");
        using var launchSettings = JsonDocument.Parse(await File.ReadAllTextAsync(launchSettingsPath));
        var profile = launchSettings.RootElement.GetProperty("profiles").GetProperty("https");
        var environment = profile.GetProperty("environmentVariables");

        int[] eventLocalLitePorts = [15184, 17073, 21219, 22155, 8025];
        int[] controlPlanePorts =
        [
            .. profile.GetProperty("applicationUrl").GetString()!
                .Split(';')
                .Select(value => new Uri(value).Port),
            new Uri(environment.GetProperty("ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL").GetString()!).Port,
            new Uri(environment.GetProperty("ASPIRE_RESOURCE_SERVICE_ENDPOINT_URL").GetString()!).Port,
        ];

        await Assert.That(controlPlanePorts.Intersect(eventLocalLitePorts)).IsEmpty();
        await Assert.That(controlPlanePorts.Distinct().Count()).IsEqualTo(controlPlanePorts.Length);

        foreach (string project in new[]
                 {
                     "Event.ControlPlane.AppHost",
                     "Event.ControlPlane.API",
                     "Event.ControlPlane.Blazor",
                 })
        {
            var document = XDocument.Load(Path.Combine(root, "src", project, $"{project}.csproj"));
            await Assert.That(document.Descendants("UserSecretsId").Single().Value)
                .IsEqualTo(SharedUserSecretsId);
        }

        foreach (string program in new[]
                 {
                     "src/Event.ControlPlane.API/Program.cs",
                     "src/Event.ControlPlane.Blazor/Program.cs",
                 })
        {
            string source = await File.ReadAllTextAsync(Path.Combine(root, program));
            await Assert.That(source).Contains("AddControlPlaneInfisicalConfiguration");
        }
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? current = new(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "Event.ControlPlane.slnx")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Repository root was not found.");
    }
}
