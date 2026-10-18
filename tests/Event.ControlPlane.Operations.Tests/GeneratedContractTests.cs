// ABOUTME: Checks generated contract currency and byte determinism without modifying checked files.
// ABOUTME: Runs the native MSBuild generation target twice in disposable output directories.

namespace Event.ControlPlane.Operations.Tests;

public sealed class GeneratedContractTests
{
    private static readonly string[] Artifacts =
    [
        "src/Event.ControlPlane.API/schemas/openapi.json",
        "src/Event.ControlPlane.Blazor/Clients/ControlPlaneApiClient.g.cs",
        "src/Event.ControlPlane.Infrastructure/Coolify/Generated/CoolifyApiClient.g.cs"
    ];

    [Test]
    [Category("Contracts")]
    public async Task GeneratedContracts_AreCurrentAndDeterministic()
    {
        string staging = Path.Combine(Path.GetTempPath(), $"control-plane-contracts-{Guid.NewGuid():N}");
        Directory.CreateDirectory(staging);
        try
        {
            var baseline = Artifacts.ToDictionary(path => path, path => File.ReadAllBytes(Repository.PathIn(path)));
            await Generate(Path.Combine(staging, "first"));
            await Generate(Path.Combine(staging, "second"));
            foreach (string artifact in Artifacts)
            {
                byte[] first = await File.ReadAllBytesAsync(Path.Combine(staging, "first", artifact));
                byte[] second = await File.ReadAllBytesAsync(Path.Combine(staging, "second", artifact));
                if (!first.AsSpan().SequenceEqual(second)) throw new InvalidDataException($"Nondeterministic contract: {artifact}");
                if (!first.AsSpan().SequenceEqual(baseline[artifact])) throw new InvalidDataException($"Stale contract: {artifact}. Run dotnet msbuild build/Contracts.proj.");
                if (!File.ReadAllBytes(Repository.PathIn(artifact)).AsSpan().SequenceEqual(baseline[artifact]))
                    throw new InvalidDataException($"Contract test modified a checked artifact: {artifact}");
            }
        }
        finally { Directory.Delete(staging, recursive: true); }
    }

    private static Task<string> Generate(string output) => Repository.Run("dotnet", "msbuild", "build/Contracts.proj", $"-p:ContractsOutputRoot={output}", "-verbosity:quiet");
}
