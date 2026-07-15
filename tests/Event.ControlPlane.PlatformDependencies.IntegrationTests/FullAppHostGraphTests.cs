// ABOUTME: Verifies the normal isolated AppHost graph starts through migrations and mandatory providers.
// ABOUTME: Proves Svix outages do not stop the core API and that Coolify remains externally owned.

using Aspire.Hosting;
using Aspire.Hosting.Testing;

namespace Event.ControlPlane.PlatformDependencies.IntegrationTests;

public sealed class FullAppHostGraphTests
{
    [Test]
    public async Task NormalGraph_MigratesBeforeHealthyApiAndSurvivesSvixOutage()
    {
        await using var testLock = await PlatformTestLock.AcquireAsync();
        var builder = await DistributedApplicationTestingBuilder
            .CreateAsync<Projects.Event_ControlPlane_AppHost>();
        var resources = builder.Resources.Select(resource => resource.Name).ToArray();

        await Assert.That(resources).Contains("control-plane-migrationservice");
        await Assert.That(resources).Contains("control-plane-api");
        await Assert.That(resources).Contains("control-plane-blazor");
        await Assert.That(resources).Contains("keycloak");
        await Assert.That(resources).Contains("cerbos-authorization");
        await Assert.That(resources).Contains("svix");
        await Assert.That(resources.Any(name => name.Contains("coolify", StringComparison.OrdinalIgnoreCase)))
            .IsFalse();

        await using var application = await builder.BuildAsync();
        await application.StartAsync();
        await application.ResourceNotifications.WaitForResourceHealthyAsync("control-plane-api")
            .WaitAsync(TimeSpan.FromMinutes(4));
        await application.ResourceNotifications.WaitForResourceHealthyAsync("control-plane-blazor")
            .WaitAsync(TimeSpan.FromMinutes(2));

        using var apiManagement = application.CreateHttpClient("control-plane-api", "management");
        using var blazor = application.CreateHttpClient("control-plane-blazor", "http");
        string ready = await WaitForReadinessAsync(apiManagement);
        using HttpResponseMessage page = await blazor.GetAsync("/alive");
        await Assert.That(ready).IsEqualTo(
            "200:{\"status\":\"Degraded\",\"expectedPolicyBundleVersion\":\"20260715_1\",\"loadedPolicyBundleVersion\":\"20260715_1\"}");
        await Assert.That(page.IsSuccessStatusCode).IsTrue();

        _ = await application.ResourceCommands.ExecuteCommandAsync("svix", "stop");
        using HttpResponseMessage aliveDuringSvixOutage = await apiManagement.GetAsync("/alive");
        string readyDuringSvixOutage = await WaitForReadinessAsync(apiManagement);
        await Assert.That(aliveDuringSvixOutage.IsSuccessStatusCode).IsTrue();
        await Assert.That(readyDuringSvixOutage).IsEqualTo(ready);

        _ = await application.ResourceCommands.ExecuteCommandAsync("svix", "start");
        await application.ResourceNotifications.WaitForResourceHealthyAsync("svix")
            .WaitAsync(TimeSpan.FromMinutes(2));
        using HttpResponseMessage aliveAfterRecovery = await apiManagement.GetAsync("/alive");
        string readyAfterRecovery = await WaitForReadinessAsync(apiManagement);
        await Assert.That(aliveAfterRecovery.IsSuccessStatusCode).IsTrue();
        await Assert.That(readyAfterRecovery).IsEqualTo(ready);
    }

    private static async Task<string> WaitForReadinessAsync(HttpClient client)
    {
        string result = string.Empty;
        for (var attempt = 0; attempt < 30; attempt++)
        {
            using HttpResponseMessage response = await client.GetAsync("/health");
            string body = await response.Content.ReadAsStringAsync();
            result = $"{(int)response.StatusCode}:{body}";
            if (response.IsSuccessStatusCode)
            {
                return result;
            }

            await Task.Delay(TimeSpan.FromSeconds(1));
        }

        return result;
    }
}
