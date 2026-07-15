// ABOUTME: Guards the mandatory provider configuration contract across runtime and deployment surfaces.
// ABOUTME: Prevents missing Svix wiring, insecure endpoint drift, and provider-selection fallback settings.

using System.Text.RegularExpressions;

namespace Event.ControlPlane.Architecture.Tests;

public sealed class MandatoryDependencyConfigurationTests
{
    [Test]
    public async Task MandatoryProviders_HaveOneTypedFailFastConfigurationContract()
    {
        string root = FindRepositoryRoot();
        string registration = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src/Event.ControlPlane.Infrastructure/InfrastructureServicesRegistration.cs"));
        string svixOptions = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src/Event.ControlPlane.Infrastructure/Webhooks/SvixOptions.cs"));
        string appHost = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src/Event.ControlPlane.AppHost/Program.cs"));
        string compose = await File.ReadAllTextAsync(Path.Combine(root, "compose.production.yaml"));
        string example = await File.ReadAllTextAsync(Path.Combine(root, ".env.example"));
        string validator = await File.ReadAllTextAsync(Path.Combine(
            root,
            "docker/production-validation/validate-production-environment.sh"));
        string optionsSources = string.Join(
            '\n',
            Directory.GetFiles(Path.Combine(root, "src"), "*Options.cs", SearchOption.AllDirectories)
                .Select(File.ReadAllText));

        await Assert.That(svixOptions).Contains("AllowInsecureLocalHttp");
        await Assert.That(registration).Contains("endpoint.IsLoopback");
        await Assert.That(registration).Contains("value.AllowInsecureLocalHttp");
        await Assert.That(registration).Contains(".ValidateOnStart()");

        await Assert.That(appHost).Contains("Svix__Endpoint");
        await Assert.That(appHost).Contains("Svix__AuthToken");
        await Assert.That(appHost).Contains("Svix__AllowInsecureLocalHttp");
        await Assert.That(appHost).Contains(".WaitFor(svix)");

        foreach (string required in new[] { "SVIX_ENDPOINT", "SVIX_AUTH_TOKEN" })
        {
            await Assert.That(compose).Contains(required);
            await Assert.That(example).Contains(required);
            await Assert.That(validator).Contains(required);
        }

        await Assert.That(compose).Contains("Svix__Endpoint");
        await Assert.That(compose).Contains("Svix__AuthToken");
        await Assert.That(validator).Contains("validate_production_url SVIX_ENDPOINT");
        await Assert.That(validator).Contains("validate_secret SVIX_AUTH_TOKEN");

        await Assert.That(Regex.IsMatch(
            optionsSources,
            "(Provider|Implementation|Fallback|UseLocal|Disabled)(Name|Mode|Selector)?\\s*\\{",
            RegexOptions.IgnoreCase)).IsFalse();
    }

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
