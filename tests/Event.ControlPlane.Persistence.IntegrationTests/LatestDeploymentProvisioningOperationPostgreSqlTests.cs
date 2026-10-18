// ABOUTME: Verifies PostgreSQL selects the newest direct deployment operation deterministically.
// ABOUTME: Excludes newer onboarding-child work while retaining terminal direct operations for resume.

using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Messaging;
using Event.ControlPlane.Domain.Operations;
using Event.ControlPlane.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Event.ControlPlane.Persistence.IntegrationTests;

public sealed class LatestDeploymentProvisioningOperationPostgreSqlTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 7, 19, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task RealPostgreSql_NewestDirectUsesCreationThenIdAndExcludesOnboardingChild()
    {
        string? administrativeConnection = Environment.GetEnvironmentVariable(
            "CONTROL_PLANE_TODO16_POSTGRES_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(administrativeConnection))
        {
            Skip.Test("Set CONTROL_PLANE_TODO16_POSTGRES_TEST_CONNECTION to run the deployment-operation query.");
            return;
        }

        string databaseName = $"cp_latest_operation_{Guid.CreateVersion7():N}";
        string connectionString = await CreateDatabaseAsync(administrativeConnection, databaseName);
        try
        {
            await using var context = CreateContext(connectionString);
            await context.Database.MigrateAsync();
            EventDeployment deployment = SeedDeployment(context);
            ProvisioningOperation expected = SeedOperations(context, deployment.Id);
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var actual = await new ProvisioningOperationRepository(context)
                .GetLatestDirectByDeploymentAsync(deployment.Id, CancellationToken.None);

            await Assert.That(actual).IsNotNull();
            await Assert.That(actual!.Id).IsEqualTo(expected.Id);
            await Assert.That(actual.Status).IsEqualTo(ProvisioningOperationStatus.Cancelled);
            await Assert.That(actual.IdempotencyRecordId).IsNotNull();
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await DropDatabaseAsync(administrativeConnection, databaseName);
        }
    }

    private static EventDeployment SeedDeployment(ControlPlaneDbContext context)
    {
        var partner = PartnerAccount.Create(
            Guid.Parse("01980b25-6400-7000-8000-000000000460"),
            "Partner",
            Now);
        var customer = CustomerAccount.Create(
            Guid.Parse("01980b25-6400-7000-8000-000000000461"),
            partner.Id,
            "Customer",
            null,
            null,
            Now);
        var connection = InfrastructureConnection.CreateCoolify(
            Guid.Parse("01980b25-6400-7000-8000-000000000462"),
            partner.Id,
            new Uri("https://coolify.invalid"),
            "team",
            "connector:01980b25640070008000000000000463",
            [CoolifyTokenPermission.Read],
            Now);
        var deployment = EventDeployment.Create(
            Guid.Parse("01980b25-6400-7000-8000-000000000464"),
            customer.Id,
            connection.Id,
            "Deployment",
            Specification(),
            Now);
        context.AddRange(partner, customer, connection, deployment);
        return deployment;
    }

    private static ProvisioningOperation SeedOperations(
        ControlPlaneDbContext context,
        Guid deploymentId)
    {
        IdempotencyRecord firstRecord = Idempotency(
            Guid.Parse("01980b25-6400-7000-8000-000000000465"),
            "first");
        IdempotencyRecord lowerRecord = Idempotency(
            Guid.Parse("01980b25-6400-7000-8000-000000000466"),
            "lower");
        IdempotencyRecord higherRecord = Idempotency(
            Guid.Parse("01980b25-6400-7000-8000-000000000467"),
            "higher");
        var first = Direct(
            Guid.Parse("01980b25-6400-7000-8000-000000000468"),
            deploymentId,
            firstRecord.Id,
            1,
            Now);
        var lower = Direct(
            Guid.Parse("01980b25-6400-7000-8000-000000000469"),
            deploymentId,
            lowerRecord.Id,
            2,
            Now.AddMinutes(1));
        var higher = Direct(
            Guid.Parse("01980b25-6400-7000-8000-000000000470"),
            deploymentId,
            higherRecord.Id,
            3,
            Now.AddMinutes(1));
        higher.Cancel(Now.AddMinutes(2));
        var onboardingChild = ProvisioningOperation.CreateInternalProvision(
            Guid.Parse("01980b25-6400-7000-8000-000000000471"),
            deploymentId,
            4,
            4,
            new string('8', 64),
            new string('9', 64),
            "onboarding",
            Now.AddMinutes(3));
        context.AddRange(
            firstRecord,
            lowerRecord,
            higherRecord,
            first,
            lower,
            higher,
            onboardingChild);
        return higher;
    }

    private static IdempotencyRecord Idempotency(Guid id, string key) =>
        IdempotencyRecord.CreateSha256(
            id,
            "/api/event-deployments/provision",
            "operator",
            key,
            new byte[32],
            Now,
            Now.AddDays(1));

    private static ProvisioningOperation Direct(
        Guid id,
        Guid deploymentId,
        Guid idempotencyRecordId,
        long revision,
        DateTimeOffset createdAt) =>
        ProvisioningOperation.CreateProvision(
            id,
            deploymentId,
            revision,
            revision,
            new string((char)('0' + revision), 64),
            new string((char)('4' + revision), 64),
            idempotencyRecordId,
            $"direct-{revision}",
            createdAt);

    private static EventDeploymentSpecification Specification() =>
        EventDeploymentSpecification.Create(
            EventDeploymentMode.SingleTenant,
            InfrastructurePlacement.ExistingManagedResources,
            EventReleaseChannel.Stable,
            "1.0.0",
            EventDomainSettings.Create(new Uri("https://event.invalid"), "event.invalid", null),
            "server",
            "project",
            EventResourceProfile.Small,
            EventIdentitySettings.Create(
                EventKeycloakMode.External,
                new Uri("https://identity.invalid"),
                "ISLAMU"),
            EventStorageSettings.Create(EventStorageMode.LocalPersistent, null),
            EventEmailSettings.Create(EventEmailMode.Disabled, null, null),
            EventBackupProfile.Standard7Days,
            EventSecretReferences.Create(
                "secret://database/primary",
                "secret://setup/token",
                "secret://keycloak/client",
                null,
                null,
                null,
                null,
                null));

    private static ControlPlaneDbContext CreateContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<ControlPlaneDbContext>();
        PersistenceServicesRegistration.ConfigureDatabase(options, connectionString);
        return new ControlPlaneDbContext(options.Options);
    }

    private static async Task<string> CreateDatabaseAsync(
        string administrativeConnection,
        string databaseName)
    {
        await using var connection = new NpgsqlConnection(administrativeConnection);
        await connection.OpenAsync();
        await using NpgsqlCommand command = connection.CreateCommand();
        command.CommandText = $"CREATE DATABASE \"{databaseName}\"";
        await command.ExecuteNonQueryAsync();
        return new NpgsqlConnectionStringBuilder(administrativeConnection)
        {
            Database = databaseName
        }.ConnectionString;
    }

    private static async Task DropDatabaseAsync(
        string administrativeConnection,
        string databaseName)
    {
        await using var connection = new NpgsqlConnection(administrativeConnection);
        await connection.OpenAsync();
        await using NpgsqlCommand command = connection.CreateCommand();
        command.CommandText = $"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE)";
        await command.ExecuteNonQueryAsync();
    }
}
