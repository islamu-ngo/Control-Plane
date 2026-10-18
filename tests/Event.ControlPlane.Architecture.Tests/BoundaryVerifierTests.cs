// ABOUTME: Exercises provenance tampering and explicit sibling verification on disposable repositories.
// ABOUTME: Keeps the real public Event repository out of ordinary test execution.

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Event.ControlPlane.Boundary;

namespace Event.ControlPlane.Architecture.Tests;

public sealed class BoundaryVerifierTests
{
    [Test]
    public async Task ProvenanceAndSiblingChecks_RejectTamperingWithoutWritingTheSibling()
    {
        string source = FindRoot();
        string directory = Path.Combine(Path.GetTempPath(), $"boundary-verifier-{Guid.NewGuid():N}");
        string root = Path.Combine(directory, "Private");
        string sibling = Path.Combine(directory, "Public");
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(sibling);
        try
        {
            const string contractPath = "deploy/provenance/public-private-boundary.json";
            JsonNode contract = JsonNode.Parse(File.ReadAllText(Path.Combine(source, contractPath)))!;
            JsonNode receipt = contract["privateRepository"]!["canonicalImportReceipt"]!;
            void Copy(string path)
            {
                string target = Path.Combine(root, path);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(Path.Combine(source, path), target);
            }
            foreach (JsonNode? artifact in receipt["artifacts"]!.AsArray()) Copy(artifact!["path"]!.GetValue<string>());
            string generatedPath = receipt["generatedArtifactsObservation"]!.GetValue<string>();
            Copy(generatedPath);
            JsonNode generated = JsonNode.Parse(File.ReadAllText(Path.Combine(root, generatedPath)))!;
            foreach (JsonNode? artifact in generated["artifacts"]!.AsArray()) Copy(artifact!["path"]!.GetValue<string>());
            contract["publicRepository"]!["relativePath"] = "../Public";
            Directory.CreateDirectory(Path.Combine(root, "deploy/provenance"));
            string contractFile = Path.Combine(root, contractPath);
            void SaveContract() => File.WriteAllText(contractFile, contract.ToJsonString());
            SaveContract();
            BoundaryVerifier.VerifyPrivate(root); // No sibling or Git repository is needed by default.

            string receiptFile = Path.Combine(root, receipt["artifacts"]![0]!["path"]!.GetValue<string>());
            byte[] original = File.ReadAllBytes(receiptFile);
            File.AppendAllText(receiptFile, "tampered");
            await Refuses(() => { BoundaryVerifier.VerifyPrivate(root); return Task.CompletedTask; });
            File.WriteAllBytes(receiptFile, original);
            string artifactPath = generated["artifacts"]![0]!["path"]!.GetValue<string>();
            generated["artifacts"]![0]!["bytes"] = -1;
            File.WriteAllText(Path.Combine(root, generatedPath), generated.ToJsonString());
            await Refuses(() => { BoundaryVerifier.VerifyPrivate(root); return Task.CompletedTask; });
            File.Copy(Path.Combine(source, generatedPath), Path.Combine(root, generatedPath), overwrite: true);
            string artifactFile = Path.Combine(root, artifactPath);
            File.Delete(artifactFile);
            File.CreateSymbolicLink(artifactFile, Path.Combine(source, artifactPath));
            await Refuses(() => { BoundaryVerifier.VerifyPrivate(root); return Task.CompletedTask; });
            File.Delete(artifactFile);
            File.Copy(Path.Combine(source, artifactPath), artifactFile);
            receipt["generatedArtifactsObservation"] = "../outside.json";
            SaveContract();
            await Refuses(() => { BoundaryVerifier.VerifyPrivate(root); return Task.CompletedTask; });
            receipt["generatedArtifactsObservation"] = generatedPath;
            SaveContract();

            Directory.CreateDirectory(Path.Combine(sibling, "legal"));
            File.WriteAllText(Path.Combine(sibling, "legal/CLA.md"), "**Version:** 1.0\noperational draft pending legal review\n");
            await Git(sibling, "init", "--initial-branch=fixture");
            await Git(sibling, "add", ".");
            await Git(sibling, "-c", "user.name=Boundary Test", "-c", "user.email=boundary@example.invalid", "commit", "-m", "fixture");
            await Git(sibling, "remote", "add", "origin", "https://example.invalid/public.git");
            string head = (await Git(sibling, "rev-parse", "HEAD")).Trim();
            const string observationPath = "deploy/provenance/reference.json";
            contract["currentReferenceObservation"] = observationPath;
            SaveContract();
            string statusFile = Path.Combine(root, "deploy/provenance/status.txt");
            File.WriteAllText(statusFile, "");
            var observation = new JsonObject
            {
                ["remote"] = "https://example.invalid/public.git", ["branch"] = "fixture", ["head"] = head,
                ["literalStatusPath"] = "status.txt", ["literalStatusSha256"] = Convert.ToHexStringLower(SHA256.HashData([]))
            };
            void SaveObservation() => File.WriteAllText(Path.Combine(root, observationPath), observation.ToJsonString());
            SaveObservation();
            await BoundaryVerifier.VerifyPublicAsync(root, sibling, verifyReference: true);
            await Refuses(() => BoundaryVerifier.VerifyPublicAsync(root, root, verifyReference: false));
            observation["head"] = new string('0', 40);
            SaveObservation();
            await BoundaryVerifier.VerifyPublicAsync(root, sibling, verifyReference: false);
            await Refuses(() => BoundaryVerifier.VerifyPublicAsync(root, sibling, verifyReference: true));
            observation["head"] = head;
            SaveObservation();
            string escape = Path.Combine(sibling, "escape.csproj");
            File.WriteAllText(escape, "<Project><PackageReference Include='Event.ControlPlane.Contracts' /></Project>");
            await Refuses(() => BoundaryVerifier.VerifyPublicAsync(root, sibling, verifyReference: false));
            File.Delete(escape);
            File.WriteAllText(Path.Combine(sibling, "dirty.txt"), "external change");
            await BoundaryVerifier.VerifyPublicAsync(root, sibling, verifyReference: false);
            await Refuses(() => BoundaryVerifier.VerifyPublicAsync(root, sibling, verifyReference: true));
            await Assert.That(File.ReadAllText(Path.Combine(sibling, "dirty.txt"))).IsEqualTo("external change");
            await Assert.That((await Git(sibling, "rev-parse", "HEAD")).Trim()).IsEqualTo(head);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Test]
    public async Task DependencyScanner_FailsClosedForMalformedXmlJsonAndDtds()
    {
        string root = Path.Combine(Path.GetTempPath(), $"boundary-malformed-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            foreach ((string name, string content) in new[] { ("bad.props", "<Project>"), ("bad.props", "<!DOCTYPE Project [<!ENTITY x SYSTEM 'file:///etc/passwd'>]><Project>&x;</Project>"), ("packages.lock.json", "{"), ("packages.lock.json", "{}") })
            {
                File.WriteAllText(Path.Combine(root, name), content);
                bool refused = false;
                try { DependencyScanner.Scan(root, isPublic: false); }
                catch (Exception exception) when (exception is System.Xml.XmlException or System.Text.Json.JsonException or InvalidDataException) { refused = true; }
                await Assert.That(refused).IsTrue();
                File.Delete(Path.Combine(root, name));
            }
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static async Task Refuses(Func<Task> check)
    {
        bool refused = false;
        try { await check(); } catch (InvalidDataException) { refused = true; }
        await Assert.That(refused).IsTrue();
    }

    private static async Task<string> Git(string root, params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch { if (!process.HasExited) process.Kill(entireProcessTree: true); throw; }
        if (process.ExitCode != 0) throw new InvalidOperationException(await error);
        return await output;
    }

    private static string FindRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "Event.ControlPlane.slnx"))) current = current.Parent;
        return current?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
