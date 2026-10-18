// ABOUTME: Compiles and executes the release policy test matrix with the pinned Cerbos engine.
// ABOUTME: Uses the same read-only, networkless validation boundary as deployment activation.

using System.Text.Json;

namespace Event.ControlPlane.Operations.Tests;

public sealed class CerbosPolicyTests
{
    [Test]
    [Category("Docker")]
    public async Task ReleaseBundle_CompilesAndPassesPolicyDecisions()
    {
        using JsonDocument matrix = JsonDocument.Parse(File.ReadAllText(Repository.PathIn("deploy/versions/mandatory-dependencies.json")));
        string image = matrix.RootElement.GetProperty("components").GetProperty("cerbos").GetProperty("serverImage").GetString()!;
        await Repository.Run("docker", "run", "--rm", "--read-only", "--network", "none", "--cap-drop", "ALL", "--security-opt", "no-new-privileges",
            "--volume", $"{Repository.PathIn("policies/cerbos")}:/policies:ro", image, "compile", "/policies");
    }
}
