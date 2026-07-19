// ABOUTME: Verifies immutable import provenance separately from mutable reference observations.
// ABOUTME: Exercises every supported project, package, and path escape across the repository boundary.

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace Event.ControlPlane.Architecture.Tests;

public sealed class PublicPrivateBoundaryTests
{
    [Test]
    public async Task Boundary_SeparatesImmutableReceiptFromMutableObservations()
    {
        string root = FindRepositoryRoot();
        string contractPath = Path.Combine(root, "deploy/provenance/public-private-boundary.json");
        string generatedPath = Path.Combine(root, "deploy/provenance/generated-artifacts-current.json");
        string observationPath = Path.Combine(root, "docs/provenance/event-reference-observation-2026-07-18.json");

        using JsonDocument document = JsonDocument.Parse(await File.ReadAllTextAsync(contractPath));
        JsonElement contract = document.RootElement;
        await Assert.That(contract.GetProperty("schemaVersion").GetInt32()).IsEqualTo(2);
        await Assert.That(contract.GetProperty("publicRepository").GetProperty("dependencyOnPrivate").GetString())
            .IsEqualTo("forbidden");
        await Assert.That(contract.GetProperty("privateRepository").GetProperty("dependencyOnPublicSource").GetString())
            .IsEqualTo("none");

        JsonElement receipt = contract.GetProperty("privateRepository").GetProperty("canonicalImportReceipt");
        await Assert.That(receipt.GetProperty("rowCount").GetInt32()).IsEqualTo(73);
        int rows = 0;
        foreach (JsonElement artifact in receipt.GetProperty("artifacts").EnumerateArray())
        {
            string relativePath = artifact.GetProperty("path").GetString()!;
            byte[] bytes = await File.ReadAllBytesAsync(Path.Combine(root, relativePath));
            await Assert.That(Convert.ToHexStringLower(SHA256.HashData(bytes)))
                .IsEqualTo(artifact.GetProperty("sha256").GetString());
            if (relativePath.EndsWith(".manifest.csv", StringComparison.Ordinal))
            {
                rows += File.ReadLines(Path.Combine(root, relativePath)).Count() - 1;
            }
        }

        await Assert.That(rows).IsEqualTo(73);
        await Assert.That(receipt.GetProperty("mutable").GetBoolean()).IsFalse();
        await Assert.That(receipt.GetProperty("generatedArtifactsObservation").GetString())
            .IsEqualTo("deploy/provenance/generated-artifacts-current.json");

        using JsonDocument generated = JsonDocument.Parse(await File.ReadAllTextAsync(generatedPath));
        foreach (JsonElement artifact in generated.RootElement.GetProperty("artifacts").EnumerateArray())
        {
            string relativePath = artifact.GetProperty("path").GetString()!;
            byte[] bytes = await File.ReadAllBytesAsync(Path.Combine(root, relativePath));
            await Assert.That(bytes.LongLength).IsEqualTo(artifact.GetProperty("bytes").GetInt64());
            await Assert.That(Convert.ToHexStringLower(SHA256.HashData(bytes)))
                .IsEqualTo(artifact.GetProperty("sha256").GetString());
        }

        using JsonDocument observation = JsonDocument.Parse(await File.ReadAllTextAsync(observationPath));
        JsonElement reference = observation.RootElement;
        await Assert.That(reference.GetProperty("remote").GetString())
            .IsEqualTo("https://github.com/islamu-ngo/Event.git");
        await Assert.That(reference.GetProperty("branch").GetString()).IsEqualTo("develop");
        await Assert.That(reference.GetProperty("head").GetString()!.Length).IsEqualTo(40);
        string statusPath = Path.Combine(root, "docs/provenance", reference.GetProperty("literalStatusPath").GetString()!);
        byte[] status = await File.ReadAllBytesAsync(statusPath);
        await Assert.That(Convert.ToHexStringLower(SHA256.HashData(status)))
            .IsEqualTo(reference.GetProperty("literalStatusSha256").GetString());

        string checker = await File.ReadAllTextAsync(Path.Combine(root, "scripts/check-public-private-boundary.sh"));
        await Assert.That(checker).Contains("--verify-current-reference");
        await Assert.That(checker).Contains("--scan-private");
        await Assert.That(checker).Contains("--scan-public");
    }

    [Test]
    public async Task DependencyScanner_RejectsEverySupportedEscapeAndAllowsLocalReferences()
    {
        string root = FindRepositoryRoot();
        string scanner = Path.Combine(root, "scripts/check-public-private-boundary.sh");
        string fixtureRoot = Path.Combine(Path.GetTempPath(), $"control-plane-boundary-{Guid.NewGuid():N}");
        Directory.CreateDirectory(fixtureRoot);

        try
        {
            var privateEscapes = new Dictionary<string, string>
            {
                ["project.csproj"] = "<Project><ProjectReference Include=\"../../Event/src/Explore.Domain/Explore.Domain.csproj\" /></Project>",
                ["package.props"] = "<Project><PackageReference Include=\"Event.Contracts\" /></Project>",
                ["single-quoted-package.props"] = "<Project><PackageReference Include='Event.Contracts' /></Project>",
                ["multiline-download.targets"] = "<Project><PackageDownload\nInclude='ISLAMU.Event.Contracts'\nVersion='[1.0.0]' /></Project>",
                ["download.targets"] = "<Project><PackageDownload Include=\"ISLAMU.Event.Contracts\" Version=\"[1.0.0]\" /></Project>",
                ["hint.props"] = "<Project><HintPath>..\\Event\\artifacts\\Event.dll</HintPath></Project>",
                ["import.targets"] = "<Project><Import Project=\"/home/amir/ISLAMU/Github/Event/build/Event.targets\" /></Project>",
                ["solution.slnx"] = "<Solution><Project Path=\"..\\Event\\src\\Explore.API\\Explore.API.csproj\" /></Solution>",
                ["NuGet.config"] = "<configuration><packageSources><add key=\"event\" value=\"../Event/packages\" /></packageSources></configuration>",
                ["packages.lock.json"] = "{\"version\":2,\"dependencies\":{\"net10.0\":{\"Event.Contracts\":{\"type\":\"Direct\",\"requested\":\"[1.0.0, )\",\"resolved\":\"1.0.0\"}}}}"
            };
            var publicEscapes = new Dictionary<string, string>
            {
                ["project.csproj"] = "<Project><ProjectReference Include=\"../../Event-Control-Plane/src/Event.ControlPlane.Domain/Event.ControlPlane.Domain.csproj\" /></Project>",
                ["package.props"] = "<Project><PackageReference Include=\"Event.ControlPlane.Contracts\" /></Project>",
                ["single-quoted-package.props"] = "<Project><PackageReference Include='Event.ControlPlane.Contracts' /></Project>",
                ["multiline-download.targets"] = "<Project><PackageDownload\nInclude='ISLAMU.Event.ControlPlane.Client'\nVersion='[1.0.0]' /></Project>",
                ["download.targets"] = "<Project><PackageDownload Include=\"ISLAMU.Event.ControlPlane.Client\" Version=\"[1.0.0]\" /></Project>",
                ["hint.props"] = "<Project><HintPath>..\\Event-Control-Plane\\artifacts\\ControlPlane.dll</HintPath></Project>",
                ["import.targets"] = "<Project><Import Project=\"/home/amir/ISLAMU/Github/Event-Control-Plane/build/private.targets\" /></Project>",
                ["solution.slnx"] = "<Solution><Project Path=\"..\\Event-Control-Plane\\src\\Event.ControlPlane.API\\Event.ControlPlane.API.csproj\" /></Solution>",
                ["nuget.config"] = "<configuration><packageSources><add key=\"private\" value=\"../Event-Control-Plane/packages\" /></packageSources></configuration>",
                ["packages.lock.json"] = "{\"version\":2,\"dependencies\":{\"net10.0\":{\"Event.ControlPlane.Contracts\":{\"type\":\"Direct\",\"requested\":\"[1.0.0, )\",\"resolved\":\"1.0.0\"}}}}"
            };

            await AssertEscapesFail(scanner, fixtureRoot, "--scan-private", privateEscapes);
            await AssertEscapesFail(scanner, fixtureRoot, "--scan-public", publicEscapes);

            var validPrivateMetadata = new Dictionary<string, string>
            {
                ["repository.props"] = "<Project><RepositoryUrl>https://github.com/islamu-ngo/Event/</RepositoryUrl></Project>",
                ["comment.targets"] = "<Project><!-- <PackageReference Include='Event.Contracts' /> --></Project>",
                ["valid.csproj"] = "<Project><ProjectReference Include=\"../src/Event.ControlPlane.Domain/Event.ControlPlane.Domain.csproj\" /><PackageReference Include=\"Microsoft.Extensions.Hosting\" /></Project>"
            };
            var validPublicMetadata = new Dictionary<string, string>
            {
                ["repository.props"] = "<Project><RepositoryUrl>https://github.com/islamu-ngo/Event-Control-Plane</RepositoryUrl></Project>",
                ["comment.targets"] = "<Project><!-- <PackageReference Include='Event.ControlPlane.Contracts' /> --></Project>",
                ["valid.csproj"] = "<Project><ProjectReference Include=\"../Explore.Domain/Explore.Domain.csproj\" /><PackageReference Include=\"MediatR\" /></Project>"
            };
            await AssertFixturesPass(scanner, fixtureRoot, "--scan-private", validPrivateMetadata);
            await AssertFixturesPass(scanner, fixtureRoot, "--scan-public", validPublicMetadata);
        }
        finally
        {
            Directory.Delete(fixtureRoot, recursive: true);
        }
    }

    private static async Task AssertEscapesFail(
        string scanner,
        string fixtureRoot,
        string mode,
        IReadOnlyDictionary<string, string> fixtures)
    {
        foreach ((string name, string contents) in fixtures)
        {
            foreach (string file in Directory.GetFiles(fixtureRoot))
            {
                File.Delete(file);
            }

            await File.WriteAllTextAsync(Path.Combine(fixtureRoot, name), contents);
            ScannerResult result = await RunScanner(scanner, mode, fixtureRoot);
            if (result.ExitCode == 0)
            {
                throw new InvalidOperationException($"Boundary scanner accepted prohibited fixture {mode} {name}.");
            }
            await Assert.That(result.Output).Contains("repository boundary");
        }
    }

    private static async Task AssertFixturesPass(
        string scanner,
        string fixtureRoot,
        string mode,
        IReadOnlyDictionary<string, string> fixtures)
    {
        foreach ((string name, string contents) in fixtures)
        {
            foreach (string file in Directory.GetFiles(fixtureRoot))
            {
                File.Delete(file);
            }

            await File.WriteAllTextAsync(Path.Combine(fixtureRoot, name), contents);
            ScannerResult result = await RunScanner(scanner, mode, fixtureRoot);
            if (result.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    $"Boundary scanner rejected valid fixture {mode} {name}: {result.Output}");
            }
        }
    }

    private static async Task<ScannerResult> RunScanner(string scanner, string mode, string fixtureRoot)
    {
        var startInfo = new ProcessStartInfo("/bin/bash")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        startInfo.ArgumentList.Add(scanner);
        startInfo.ArgumentList.Add(mode);
        startInfo.ArgumentList.Add(fixtureRoot);
        using var process = Process.Start(startInfo)!;
        string output = await process.StandardOutput.ReadToEndAsync() + await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return new ScannerResult(process.ExitCode, output);
    }

    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "Event.ControlPlane.slnx")))
        {
            current = current.Parent;
        }

        return current?.FullName ?? throw new InvalidOperationException("Repository root was not found.");
    }

    private sealed record ScannerResult(int ExitCode, string Output);
}
