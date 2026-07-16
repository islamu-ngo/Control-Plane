// ABOUTME: Guards the focused EF configuration split against runtime-model and migration drift.
// ABOUTME: Provides an isolated changed-facet probe for the Partner display-name mapping.

using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Event.ControlPlane.Persistence.IntegrationTests;

public sealed class Task8EfConfigurationModelParityTests
{
    private const string ChangedFacetEnvironmentVariable = "CONTROL_PLANE_TASK8_CHANGED_MODEL_FACET";
    private const string PartnerDisplayNameMaxLengthFacet = "PartnerAccount.DisplayName.MaxLength";
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    [Test]
    public async Task RuntimeModel_MatchesSnapshotAndRecordedMigrationHash()
    {
        await using var context = CreateContext();

        await Assert.That(context.Database.HasPendingModelChanges()).IsFalse();
        await Assert.That(ComputeMigrationHash()).IsEqualTo(ComputeTask1MigrationBaselineHash());
    }

    private static ControlPlaneDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ControlPlaneDbContext>();
        PersistenceServicesRegistration.ConfigureDatabase(
            options,
            "Host=localhost;Database=task8_model_parity");

        if (string.Equals(
                Environment.GetEnvironmentVariable(ChangedFacetEnvironmentVariable),
                PartnerDisplayNameMaxLengthFacet,
                StringComparison.Ordinal))
        {
            options.ReplaceService<IModelCustomizer, ChangedPartnerDisplayNameModelCustomizer>();
        }

        return new ControlPlaneDbContext(options.Options);
    }

    private static string ComputeMigrationHash()
    {
        var migrations = Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.Persistence/Migrations");
        var manifest = new StringBuilder();

        foreach (var path in Directory.EnumerateFiles(migrations, "*.cs", SearchOption.AllDirectories)
                     .Order(StringComparer.Ordinal))
        {
            var relativePath = Path.GetRelativePath(RepositoryRoot, path).Replace('\\', '/');
            var fileHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
            manifest.Append(fileHash).Append("  ").Append(relativePath).Append('\n');
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(manifest.ToString())))
            .ToLowerInvariant();
    }

    private static string ComputeTask1MigrationBaselineHash()
    {
        var manifestPath = Path.Combine(
            RepositoryRoot,
            "tests/Event.ControlPlane.Architecture.Tests/Fixtures/task-1-control-plane-structure-mvc-alignment.hashes.txt");
        var manifest = new StringBuilder();

        foreach (var line in File.ReadLines(manifestPath)
                     .Where(line => line.Contains(
                         "  src/Event.ControlPlane.Persistence/Migrations/",
                         StringComparison.Ordinal))
                     .OrderBy(
                         line => line[(line.IndexOf("  ", StringComparison.Ordinal) + 2)..],
                         StringComparer.Ordinal))
        {
            manifest.Append(line).Append('\n');
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(manifest.ToString())))
            .ToLowerInvariant();
    }

    private static string FindRepositoryRoot([CallerFilePath] string sourceFilePath = "")
    {
        foreach (var startPath in new[]
                 {
                     Environment.CurrentDirectory,
                     AppContext.BaseDirectory,
                     Path.GetDirectoryName(sourceFilePath)!
                 })
        {
            var directory = new DirectoryInfo(startPath);
            while (directory is not null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "Event.ControlPlane.slnx")))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }
        }

        throw new DirectoryNotFoundException("Could not locate Event.ControlPlane.slnx.");
    }

    private sealed class ChangedPartnerDisplayNameModelCustomizer(
        ModelCustomizerDependencies dependencies)
        : ModelCustomizer(dependencies)
    {
        public override void Customize(ModelBuilder modelBuilder, DbContext context)
        {
            base.Customize(modelBuilder, context);
            modelBuilder.Entity<PartnerAccount>()
                .Property(entity => entity.DisplayName)
                .HasMaxLength(201);
        }
    }
}
