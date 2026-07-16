// ABOUTME: Guards the closed mandatory dependency architecture across runtime source and generated contracts.
// ABOUTME: Requires one provider per capability and rejects local engines, selectors, fallbacks, and SDK leakage.

namespace Event.ControlPlane.Architecture.Tests;

public sealed class MandatoryArchitectureAcceptanceTests
{
    [Test]
    public async Task Runtime_HasOneProviderPerCapabilityAndNoCompatibilityEngine()
    {
        string root = FindRepositoryRoot();
        string script = await File.ReadAllTextAsync(Path.Combine(root, "scripts/check-mandatory-architecture.sh"));

        foreach (string required in new[]
        {
            "Event.ControlPlane.Architecture.Tests", "Event.ControlPlane.Application.UnitTests",
            "Event.ControlPlane.API.IntegrationTests", "Event.ControlPlane.Infrastructure.IntegrationTests",
            "Event.ControlPlane.PlatformDependencies.IntegrationTests", "check-cerbos-policies.sh",
            "check-generated-contracts.sh"
        })
        {
            await Assert.That(script).Contains(required);
        }

        string runtime = await ReadCurrentSourceAsync(Path.Combine(root, "src"));
        foreach (string forbidden in new[]
        {
            "IRequestAuthorizer", "AuthorizationDecision", "HumanOperatorRequestAuthorizer",
            "PartnerMachineRequestAuthorizer", "IClientOnboardingCallbackSender",
            "ClientOnboardingCallbackDelivery", "CallbackSubscription", "CallbackDeliveryWorker",
            "ProviderSelector", "FallbackProvider", "NullCerbos", "LocalCerbos"
        })
        {
            await Assert.That(runtime).DoesNotContain(forbidden);
        }

        string application = await ReadCurrentSourceAsync(Path.Combine(root, "src/Event.ControlPlane.Application"));
        string domain = await ReadCurrentSourceAsync(Path.Combine(root, "src/Event.ControlPlane.Domain"));
        foreach (string forbidden in new[] { "Cerbos.Sdk", "HttpClient", "GrpcChannel", "Svix." })
        {
            await Assert.That(application).DoesNotContain(forbidden);
            await Assert.That(domain).DoesNotContain(forbidden);
        }

        await Assert.That(Count(runtime, "AddSingleton<ICerbosDecisionClient, CerbosDecisionClient>()")).IsEqualTo(1);
        await Assert.That(Count(runtime, "AddSingleton<ISvixMessagePublisher, SvixMessagePublisher>()")).IsEqualTo(1);
        await Assert.That(runtime).Contains("AuthorizationBehavior<TRequest, TResponse>");
        await Assert.That(runtime).Contains("ControlPlaneHalAuthorizationFilter");
        await Assert.That(runtime).Contains("WebhookPortalController");
        await Assert.That(runtime).DoesNotContain("MapWebhookPortalEndpoints");

        string generated = await File.ReadAllTextAsync(
            Path.Combine(root, "src/Event.ControlPlane.Blazor/Clients/ControlPlaneApiClient.g.cs"));
        await Assert.That(generated).DoesNotContain("CallbackSubscription");
        await Assert.That(generated).DoesNotContain("CallbackDelivery");
    }

    private static async Task<string> ReadCurrentSourceAsync(string path)
    {
        string[] files = Directory.GetFiles(path, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToArray();
        return string.Join('\n', await Task.WhenAll(files.Select(file => File.ReadAllTextAsync(file))));
    }

    private static int Count(string source, string value) =>
        source.Split(value, StringSplitOptions.None).Length - 1;

    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "Event.ControlPlane.slnx")))
        {
            current = current.Parent;
        }

        return current?.FullName
            ?? throw new InvalidOperationException("Repository root was not found.");
    }
}
