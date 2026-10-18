// ABOUTME: Exercises complete, partial, corrupted, symlinked, and hostile recovery sets.
// ABOUTME: Offers a read-only check of an explicitly supplied operator recovery set, not a restore claim.

using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace Event.ControlPlane.Operations.Tests;

public sealed class RecoverySetTests
{
    [Test]
    [Category("RecoverySet")]
    public async Task SuppliedRecoverySet_IsIntegrityCheckedBeforeRestore()
    {
        string? path = Environment.GetEnvironmentVariable("CONTROL_PLANE_RECOVERY_SET");
        if (string.IsNullOrWhiteSpace(path))
        {
            Skip.Test("Set CONTROL_PLANE_RECOVERY_SET to validate a real recovery set. This is not a restore drill.");
            return;
        }
        RecoverySetValidator.Validate(Repository.Root, path);
        await Assert.That(Directory.Exists(path)).IsTrue();
    }

    [Test]
    public async Task RecoveryValidation_RejectsPartialCorruptAndHostileSets()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"control-plane-recovery-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            string recovery = Path.Combine(directory, "recovery");
            foreach (string scenario in new[] { "valid", "missing", "checksum", "duplicate", "unlisted", "unexpected", "malformed", "excluded", "contract", "topology", "version", "symlink", "root-symlink", "traversal", "absolute", "archive-symlink", "archive-hardlink", "archive-missing", "archive-content", "archive-duplicate" })
            {
                CreateFixture(recovery);
                switch (scenario)
                {
                    case "missing": File.Delete(Path.Combine(recovery, "control-plane.dump")); break;
                    case "checksum": File.AppendAllText(Path.Combine(recovery, "control-plane.dump"), "corrupted"); break;
                    case "duplicate": File.AppendAllLines(Path.Combine(recovery, "SHA256SUMS"), [File.ReadLines(Path.Combine(recovery, "SHA256SUMS")).First()]); break;
                    case "unlisted": File.WriteAllLines(Path.Combine(recovery, "SHA256SUMS"), File.ReadAllLines(Path.Combine(recovery, "SHA256SUMS")).Skip(1)); break;
                    case "unexpected": File.AppendAllText(Path.Combine(recovery, "SHA256SUMS"), new string('a', 64) + "  surprise\n"); break;
                    case "malformed": File.WriteAllText(Path.Combine(recovery, "SHA256SUMS"), "../unsafe\n"); break;
                    case "excluded": File.WriteAllText(Path.Combine(recovery, "plaintext-secrets"), "forbidden"); break;
                    case "contract": File.AppendAllText(Path.Combine(recovery, "recovery-contract.json"), " "); WriteChecksums(recovery); break;
                    case "topology": File.AppendAllText(Path.Combine(recovery, "topology-contract.json"), " "); WriteChecksums(recovery); break;
                    case "version": File.WriteAllText(Path.Combine(recovery, "cerbos-bundle-version.txt"), "wrong"); WriteChecksums(recovery); break;
                    case "symlink":
                        File.Delete(Path.Combine(recovery, "control-plane.dump"));
                        File.CreateSymbolicLink(Path.Combine(recovery, "control-plane.dump"), Path.Combine(directory, "missing-target"));
                        break;
                    case "root-symlink": Directory.CreateSymbolicLink(Path.Combine(directory, "linked"), recovery); break;
                    case "traversal": case "absolute": case "archive-symlink": case "archive-hardlink": case "archive-missing": case "archive-content": case "archive-duplicate":
                        WriteHostileArchive(recovery, scenario); WriteChecksums(recovery); break;
                }

                bool refused = false;
                try { RecoverySetValidator.Validate(Repository.Root, scenario == "root-symlink" ? Path.Combine(directory, "linked") : recovery); }
                catch (InvalidDataException) { refused = true; }
                await Assert.That(refused).IsEqualTo(scenario != "valid");
                Directory.Delete(recovery, recursive: true);
            }
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static void CreateFixture(string recovery)
    {
        Directory.CreateDirectory(recovery);
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Repository.PathIn("deploy/backup/control-plane-recovery-set.json")));
        foreach (JsonElement name in document.RootElement.GetProperty("requiredArtifacts").EnumerateArray())
            File.WriteAllText(Path.Combine(recovery, name.GetString()!), "fixture");
        File.Copy(Repository.PathIn("deploy/backup/control-plane-recovery-set.json"), Path.Combine(recovery, "recovery-contract.json"), overwrite: true);
        File.Copy(Repository.PathIn("deploy/coolify/control-plane-topologies.json"), Path.Combine(recovery, "topology-contract.json"), overwrite: true);
        File.Copy(Repository.PathIn("policies/cerbos/BUNDLE_VERSION"), Path.Combine(recovery, "cerbos-bundle-version.txt"), overwrite: true);
        using (var output = File.Create(Path.Combine(recovery, "cerbos-policy-bundle.tgz")))
        using (var gzip = new GZipStream(output, CompressionMode.Compress))
            TarFile.CreateFromDirectory(Repository.PathIn("policies/cerbos"), gzip, includeBaseDirectory: false);
        WriteChecksums(recovery);
    }

    private static void WriteChecksums(string recovery) => File.WriteAllLines(Path.Combine(recovery, "SHA256SUMS"),
        Directory.GetFiles(recovery).Where(path => Path.GetFileName(path) != "SHA256SUMS")
            .Select(path => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))) + "  " + Path.GetFileName(path)));

    private static void WriteHostileArchive(string recovery, string scenario)
    {
        using var output = File.Create(Path.Combine(recovery, "cerbos-policy-bundle.tgz"));
        using var gzip = new GZipStream(output, CompressionMode.Compress);
        using var writer = new TarWriter(gzip);
        string name = scenario switch { "traversal" => "../escape", "absolute" => "/escape", _ => "BUNDLE_VERSION" };
        TarEntryType type = scenario switch { "archive-symlink" => TarEntryType.SymbolicLink, "archive-hardlink" => TarEntryType.HardLink, _ => TarEntryType.RegularFile };
        var entry = new PaxTarEntry(type, name);
        if (type is TarEntryType.SymbolicLink or TarEntryType.HardLink) entry.LinkName = "../escape";
        else entry.DataStream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(scenario == "archive-content" ? "wrong" : File.ReadAllText(Repository.PathIn("policies/cerbos/BUNDLE_VERSION"))));
        writer.WriteEntry(entry);
        if (scenario == "archive-duplicate") writer.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = new MemoryStream([1]) });
        entry.DataStream?.Dispose();
    }
}
