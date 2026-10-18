// ABOUTME: Verifies immutable import receipts independently of mutable generated observations.
// ABOUTME: Reads an explicitly selected public repository with before/after Git drift detection.

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace Event.ControlPlane.Boundary;

public static class BoundaryVerifier
{
    public static void VerifyPrivate(string root)
    {
        using JsonDocument document = Load(root, "deploy/provenance/public-private-boundary.json");
        JsonElement contract = document.RootElement;
        JsonElement receipt = contract.GetProperty("privateRepository").GetProperty("canonicalImportReceipt");
        JsonElement contributions = contract.GetProperty("externalContributions");
        Require(contract.GetProperty("schemaVersion").GetInt32() == 2
            && contract.GetProperty("publicRepository").GetProperty("dependencyOnPrivate").GetString() == "forbidden"
            && contract.GetProperty("privateRepository").GetProperty("dependencyOnPublicSource").GetString() == "none"
            && !receipt.GetProperty("mutable").GetBoolean() && receipt.GetProperty("rowCount").GetInt32() == 73
            && contract.GetProperty("sharedExtraction").GetProperty("decision").GetString() == "requires-separate-approval-and-genuine-reuse"
            && contributions.GetProperty("claPath").GetString() == "legal/CLA.md"
            && contributions.GetProperty("claVersion").GetString() == "1.0"
            && contributions.GetProperty("legalStatus").GetString() == "operational-draft-pending-legal-review",
            "Public/private boundary contract is invalid.");

        int rows = 0;
        foreach (JsonElement artifact in receipt.GetProperty("artifacts").EnumerateArray())
        {
            string path = ArtifactPath(root, artifact.GetProperty("path").GetString()!);
            VerifyHash(path, artifact);
            if (path.EndsWith(".manifest.csv", StringComparison.Ordinal)) rows += File.ReadLines(path).Count() - 1;
        }
        Require(rows == 73, "Canonical import receipt must contain exactly 73 manifest rows.");
        using JsonDocument generated = Load(root, receipt.GetProperty("generatedArtifactsObservation").GetString()!);
        foreach (JsonElement artifact in generated.RootElement.GetProperty("artifacts").EnumerateArray())
        {
            string path = ArtifactPath(root, artifact.GetProperty("path").GetString()!);
            VerifyHash(path, artifact);
            Require(new FileInfo(path).Length == artifact.GetProperty("bytes").GetInt64(), $"Generated artifact length drift: {path}");
        }
        DependencyScanner.Scan(root, isPublic: false);
    }

    public static async Task VerifyPublicAsync(string root, string publicRoot, bool verifyReference)
    {
        using JsonDocument document = Load(root, "deploy/provenance/public-private-boundary.json");
        JsonElement contract = document.RootElement;
        string expectedRoot = Path.GetFullPath(Path.Combine(root, contract.GetProperty("publicRepository").GetProperty("relativePath").GetString()!));
        Require(Path.GetFullPath(publicRoot) == expectedRoot, "Explicit sibling path differs from the boundary contract.");
        string beforeHead = await Git(publicRoot, "rev-parse", "HEAD");
        string beforeStatus = await Git(publicRoot, "status", "--short", "--untracked-files=all");
        try
        {
            string cla = File.ReadAllText(ArtifactPath(publicRoot, "legal/CLA.md"));
            Require(cla.Contains("**Version:** 1.0", StringComparison.Ordinal)
                && cla.Contains("operational draft pending legal review", StringComparison.OrdinalIgnoreCase), "Public CLA is missing its required draft/version notice.");
            DependencyScanner.Scan(publicRoot, isPublic: true);
            if (verifyReference)
            {
                string observationPath = ArtifactPath(root, contract.GetProperty("currentReferenceObservation").GetString()!);
                using JsonDocument observation = JsonDocument.Parse(File.ReadAllText(observationPath));
                JsonElement reference = observation.RootElement;
                Require((await Git(publicRoot, "remote", "get-url", "origin")).TrimEnd() == reference.GetProperty("remote").GetString(), "Current Event remote differs from the dated observation.");
                Require((await Git(publicRoot, "branch", "--show-current")).TrimEnd() == reference.GetProperty("branch").GetString(), "Current Event branch differs from the dated observation.");
                Require(beforeHead.TrimEnd() == reference.GetProperty("head").GetString(), "Current Event HEAD differs from the dated observation.");
                string statusPath = ArtifactPath(Path.GetDirectoryName(observationPath)!, reference.GetProperty("literalStatusPath").GetString()!);
                VerifyHash(statusPath, reference, "literalStatusSha256");
                Require(File.ReadAllText(statusPath) == beforeStatus, "Current Event literal status differs from the dated observation.");
            }
        }
        finally
        {
            Require(beforeHead == await Git(publicRoot, "rev-parse", "HEAD")
                && beforeStatus == await Git(publicRoot, "status", "--short", "--untracked-files=all"),
                "Public repository drifted during verification; an external writer changed it.");
        }
    }

    private static JsonDocument Load(string root, string relative) => JsonDocument.Parse(File.ReadAllText(ArtifactPath(root, relative)));

    private static string ArtifactPath(string root, string relative)
    {
        string fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        string path = Path.GetFullPath(Path.Combine(root, relative));
        Require(!Path.IsPathRooted(relative) && path.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal), "Provenance path escapes its repository.");
        for (string? current = path; current != fullRoot && current is not null; current = Path.GetDirectoryName(current))
            Require(new FileInfo(current).LinkTarget is null && new DirectoryInfo(current).LinkTarget is null, "Provenance path follows a symbolic link.");
        return path;
    }

    private static void VerifyHash(string path, JsonElement artifact, string property = "sha256") =>
        Require(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))) == artifact.GetProperty(property).GetString(), $"Provenance hash drift: {path}");

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    private static async Task<string> Git(string root, params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        start.Environment["GIT_OPTIONAL_LOCKS"] = "0";
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch { if (!process.HasExited) process.Kill(entireProcessTree: true); throw; }
        Require(process.ExitCode == 0, $"Git boundary verification failed: {await error}");
        return await output;
    }
}
