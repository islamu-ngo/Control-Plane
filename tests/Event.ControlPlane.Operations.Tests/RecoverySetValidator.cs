// ABOUTME: Validates recovery-set integrity and release compatibility before any restoration.
// ABOUTME: Compares policy archive streams without extracting untrusted paths or links.

using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Event.ControlPlane.Operations.Tests;

internal static class RecoverySetValidator
{
    internal static void Validate(string root, string recoverySet)
    {
        Require(Directory.Exists(recoverySet) && !IsLink(recoverySet), "Recovery-set path must be a real directory.");
        string contractPath = Path.Combine(root, "deploy/backup/control-plane-recovery-set.json");
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(contractPath));
        JsonElement contract = document.RootElement;
        Require(contract.GetProperty("schemaVersion").GetInt32() == 1 && contract.GetProperty("contract").GetString() == "mandatory-v1", "Invalid recovery contract.");
        string[] required = contract.GetProperty("requiredArtifacts").EnumerateArray().Select(item => item.GetString()!).ToArray();
        Require(required.Length > 0 && required.Distinct(StringComparer.Ordinal).Count() == required.Length, "Invalid required artifact list.");
        foreach (string artifact in required)
        {
            Require(Regex.IsMatch(artifact, @"\A[A-Za-z0-9._-]+\z", RegexOptions.CultureInvariant) && artifact is not ("." or ".."), "Unsafe artifact name.");
            string path = Path.Combine(recoverySet, artifact);
            Require(File.Exists(path) && !IsLink(path), $"Missing or symlinked artifact: {artifact}");
        }
        foreach (JsonElement item in contract.GetProperty("excludedArtifacts").EnumerateArray())
        {
            string path = Path.Combine(recoverySet, item.GetString()!);
            Require(!Path.Exists(path) && !IsLink(path), $"Excluded artifact is present: {item.GetString()}");
        }

        var expected = required.Where(name => name != "SHA256SUMS").ToHashSet(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string line in File.ReadLines(Path.Combine(recoverySet, "SHA256SUMS")))
        {
            Match match = Regex.Match(line, @"\A(?<hash>[0-9a-fA-F]{64})  (?<name>[A-Za-z0-9._-]+)\z", RegexOptions.CultureInvariant);
            Require(match.Success, "Unsafe or malformed checksum entry.");
            string name = match.Groups["name"].Value;
            Require(expected.Contains(name) && seen.Add(name), "Unexpected or duplicate checksum entry.");
            using var stream = File.OpenRead(Path.Combine(recoverySet, name));
            Require(Convert.ToHexStringLower(SHA256.HashData(stream)).Equals(match.Groups["hash"].Value, StringComparison.OrdinalIgnoreCase), $"Checksum mismatch: {name}");
        }
        Require(seen.SetEquals(expected), "Incomplete checksum manifest.");
        Require(File.ReadAllBytes(contractPath).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(recoverySet, "recovery-contract.json"))), "Recovery contract differs from this release.");
        Require(File.ReadAllBytes(Path.Combine(root, "deploy/coolify/control-plane-topologies.json")).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(recoverySet, "topology-contract.json"))), "Topology differs from this release.");
        Require(File.ReadAllText(Path.Combine(root, "policies/cerbos/BUNDLE_VERSION")).TrimEnd('\n') == File.ReadAllText(Path.Combine(recoverySet, "cerbos-bundle-version.txt")).TrimEnd('\n'), "Cerbos bundle version differs from this release.");
        ValidatePolicyArchive(Path.Combine(root, "policies/cerbos"), Path.Combine(recoverySet, "cerbos-policy-bundle.tgz"));
    }

    private static void ValidatePolicyArchive(string policies, string archive)
    {
        var files = Directory.GetFiles(policies, "*", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetRelativePath(policies, path).Replace('\\', '/'), StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        using var input = File.OpenRead(archive);
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        using var reader = new TarReader(gzip);
        while (reader.GetNextEntry() is { } entry)
        {
            string name = entry.Name;
            Require(!name.StartsWith('/') && !name.Contains('\\') && !name.Contains(':')
                && !name.Split('/').Contains(".."), "Unsafe policy archive path.");
            while (name.StartsWith("./", StringComparison.Ordinal)) name = name[2..];
            name = name.TrimEnd('/');
            if (entry.EntryType == TarEntryType.Directory)
            {
                Require(name is "" or "." || Directory.Exists(Path.Combine(policies, name)), "Unexpected policy archive directory.");
                continue;
            }
            Require(entry.EntryType is TarEntryType.RegularFile or TarEntryType.V7RegularFile, "Policy archive contains a link or special file.");
            Require(files.TryGetValue(name, out string? expected) && seen.Add(name), "Unexpected or duplicate policy archive entry.");
            Require(entry.Length == new FileInfo(expected!).Length && entry.DataStream is not null, "Policy archive file length differs.");
            using var source = File.OpenRead(expected!);
            Require(SHA256.HashData(source).AsSpan().SequenceEqual(SHA256.HashData(entry.DataStream!)), "Policy archive content differs from this release.");
        }
        Require(seen.SetEquals(files.Keys), "Policy archive is incomplete.");
    }

    private static bool IsLink(string path) => new FileInfo(path).LinkTarget is not null || new DirectoryInfo(path).LinkTarget is not null;

    private static void Require(bool condition, string reason)
    {
        if (!condition) throw new InvalidDataException("Recovery set refused: " + reason);
    }
}
