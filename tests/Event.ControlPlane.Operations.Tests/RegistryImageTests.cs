// ABOUTME: Resolves every release image at its exact registry digest and Linux amd64 manifest.
// ABOUTME: Fails on unavailable registries or identity drift instead of accepting local image caches.

using System.Text.Json;
using System.Text.RegularExpressions;

namespace Event.ControlPlane.Operations.Tests;

public sealed class RegistryImageTests
{
    [Test]
    [Category("Registry")]
    public async Task ReleaseImages_ResolveExactRegistryAndPlatformDigests()
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Repository.PathIn("deploy/versions/mandatory-dependencies.json")));
        JsonElement components = document.RootElement.GetProperty("components");
        var images = new Dictionary<string, string?>();
        foreach ((string component, string property) in new[]
        {
            ("dotnet", "sdkImage"), ("dotnet", "runtimeImage"), ("postgresql", "image"),
            ("keycloak", "image"), ("keycloak", "provisionerImage"), ("cerbos", "serverImage"), ("svix", "serverImage")
        }) images[components.GetProperty(component).GetProperty(property).GetString()!] = null;
        images[document.RootElement.GetProperty("releaseImages").GetProperty("productionValidationBase").GetString()!] = null;
        JsonElement observability = components.GetProperty("observability");
        foreach (string name in new[] { "prometheus", "otelCollector" })
            images[observability.GetProperty(name + "Image").GetString()!] = observability.GetProperty(name + "LinuxAmd64Digest").GetString();

        foreach ((string image, string? platformDigest) in images)
        {
            string result = await Repository.Run("docker", "buildx", "imagetools", "inspect", image, "--format",
                "{{.Name}}|{{.Manifest.Digest}}|{{range .Manifest.Manifests}}{{if and (eq .Platform.OS \"linux\") (eq .Platform.Architecture \"amd64\")}}linux/amd64={{.Digest}}{{end}}{{end}}");
            ValidateIdentity(image, platformDigest, result.Trim());
        }
    }

    internal static void ValidateIdentity(string image, string? platformDigest, string result)
    {
        string[] fields = result.Split('|');
        if (!Regex.IsMatch(image, "@sha256:[0-9a-f]{64}$", RegexOptions.CultureInvariant)
            || fields.Length != 3 || fields[0] != image || fields[1] != image.Split('@')[1]
            || !Regex.IsMatch(fields[2], "^linux/amd64=sha256:[0-9a-f]{64}$", RegexOptions.CultureInvariant)
            || platformDigest is not null && fields[2] != "linux/amd64=" + platformDigest)
            throw new InvalidDataException($"Registry identity or Linux amd64 digest drift: {image}");
    }

    [Test]
    public async Task RegistryIdentity_RejectsWrongNamesDigestsAndMissingPlatforms()
    {
        string digest = "sha256:" + new string('a', 64);
        string image = "example.invalid/image@" + digest;
        string valid = $"{image}|{digest}|linux/amd64={digest}";
        ValidateIdentity(image, digest, valid);
        foreach (string invalid in new[] { valid.Replace("example.invalid", "other.invalid"), valid.Replace("|" + digest + "|", "|sha256:bad|"), $"{image}|{digest}|", valid.Replace("linux/amd64", "linux/arm64") })
        {
            bool refused = false;
            try { ValidateIdentity(image, digest, invalid); } catch (InvalidDataException) { refused = true; }
            await Assert.That(refused).IsTrue();
        }
        bool wrongPlatformRefused = false;
        try { ValidateIdentity(image, "sha256:" + new string('b', 64), valid); } catch (InvalidDataException) { wrongPlatformRefused = true; }
        await Assert.That(wrongPlatformRefused).IsTrue();
    }
}
