// ABOUTME: Verifies offline last-Owner recovery against a disposable real PostgreSQL database.
// ABOUTME: Proves process exclusivity, immutable evidence, and rollback when evidence persistence fails.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Features.Operators;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TUnit.Core;

namespace Event.ControlPlane.Persistence.IntegrationTests;

public sealed class LastOwnerRecoveryPostgreSqlTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 14, 23, 0, 0, TimeSpan.Zero);
    private static readonly Guid OriginalOwnerId =
        Guid.Parse("01980fc9-6800-7000-8000-000000000001");
    private static readonly Guid TargetId =
        Guid.Parse("01980fc9-6800-7000-8000-000000000002");
    private static readonly Guid RollbackTargetId =
        Guid.Parse("01980fc9-6800-7000-8000-000000000003");
    private static readonly Guid PartnerId =
        Guid.Parse("01980fc9-6800-7000-8000-000000000004");

    [Test]
    public async Task ExclusiveOperationLock_ExposesSeparateRuntimeAndRecoveryLeases()
    {
        var methods = typeof(ControlPlaneExclusiveOperationLock)
            .GetMethods()
            .Select(method => method.Name)
            .ToArray();

        await Assert.That(methods).Contains("TryAcquireRuntimeLeaseAsync");
        await Assert.That(methods).Contains("TryAcquireRecoveryLeaseAsync");
        await Assert.That(typeof(ControlPlaneOperationLease).GetMethod(
                "ReleaseAsync",
                [typeof(CancellationToken)]))
            .IsNotNull();
    }

    [Test]
    [Timeout(15_000)]
    public async Task RealPostgreSql_PreCanceledRuntimeReleaseDropsTheSessionLock(
        CancellationToken testCancellationToken)
    {
        var connectionString = Environment.GetEnvironmentVariable(
            "CONTROL_PLANE_POSTGRES_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Skip.Test("Set CONTROL_PLANE_POSTGRES_TEST_CONNECTION to run real PostgreSQL recovery tests.");
            return;
        }

        var operationLock = new ControlPlaneExclusiveOperationLock(connectionString);
        ControlPlaneOperationLease runtime = await operationLock.TryAcquireRuntimeLeaseAsync(
                testCancellationToken)
            ?? throw new InvalidOperationException("The runtime lease was not acquired.");
        try
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            try
            {
                await runtime.ReleaseAsync(cancellation.Token);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
            }

            await using ControlPlaneOperationLease? recovery =
                await operationLock.TryAcquireRecoveryLeaseAsync(testCancellationToken);
            await Assert.That(recovery).IsNotNull();
        }
        finally
        {
            await runtime.DisposeAsync();
        }
    }

    [Test]
    public async Task RealPostgreSql_EnforcesExclusiveRecoveryAndAtomicEvidence()
    {
        var administrativeConnection = Environment.GetEnvironmentVariable(
            "CONTROL_PLANE_POSTGRES_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(administrativeConnection))
        {
            Skip.Test("Set CONTROL_PLANE_POSTGRES_TEST_CONNECTION to run real PostgreSQL recovery tests.");
            return;
        }

        var databaseName = $"cp_recovery_{Guid.CreateVersion7():N}";
        var testConnection = await CreateDatabaseAsync(administrativeConnection, databaseName);
        try
        {
            await AssertExclusiveLeasesAsync(testConnection);
            await AssertRecoveryAndRollbackAsync(testConnection);
        }
        finally
        {
            await DropDatabaseAsync(administrativeConnection, databaseName);
        }
    }

    private static async Task AssertExclusiveLeasesAsync(string connectionString)
    {
        var operationLock = new ControlPlaneExclusiveOperationLock(connectionString);
        await using (var runtimeOne = await operationLock.TryAcquireRuntimeLeaseAsync(CancellationToken.None))
        await using (var runtimeTwo = await operationLock.TryAcquireRuntimeLeaseAsync(CancellationToken.None))
        {
            await Assert.That(runtimeOne).IsNotNull();
            await Assert.That(runtimeTwo).IsNotNull();
            await Assert.That(await operationLock.TryAcquireRecoveryLeaseAsync(CancellationToken.None)).IsNull();
        }

        await using var recovery = await operationLock.TryAcquireRecoveryLeaseAsync(CancellationToken.None);
        await Assert.That(recovery).IsNotNull();
        await Assert.That(await operationLock.TryAcquireRuntimeLeaseAsync(CancellationToken.None)).IsNull();
    }

    private static async Task AssertRecoveryAndRollbackAsync(string connectionString)
    {
        await using (var context = CreateContext(connectionString))
        {
            await CreateRecoverySchemaAsync(context);
            await SeedAsync(context);
            var service = Service(
                new OperatorAccountRepository(context),
                new ControlPlaneInitializationRepository(context),
                new AuditEntryRepository(context),
                new ControlPlaneUnitOfWork(context));
            var target = await context.OperatorAccounts
                .Include(account => account.RoleAssignments)
                .SingleAsync(account => account.Id == TargetId);

            var result = await service.RecoverAsync(
                Request(TargetId, target.Revision, "postgres-success"),
                CancellationToken.None);

            await Assert.That(result.Status).IsEqualTo(LastOwnerRecoveryStatus.Recovered);
        }

        await using (var verification = CreateContext(connectionString))
        {
            var initialization = await verification.ControlPlaneInitialization.SingleAsync();
            var target = await verification.OperatorAccounts
                .Include(account => account.RoleAssignments)
                .SingleAsync(account => account.Id == TargetId);
            var evidence = await verification.AuditEntries.SingleAsync();
            await Assert.That(initialization.IsClosed).IsTrue();
            await Assert.That(initialization.Revision).IsEqualTo(2);
            await Assert.That(target.IsOwner).IsTrue();
            await Assert.That(evidence.Outcome).IsEqualTo(AuditOutcome.Succeeded);
            await Assert.That(evidence.Metadata.ContainsKey("keycloakSubject")).IsFalse();

            target.Disable(Now.AddMinutes(1));
            var rollbackTarget = DisabledAuditor(RollbackTargetId, "rollback-subject");
            await verification.OperatorAccounts.AddAsync(rollbackTarget);
            await verification.SaveChangesAsync();
        }

        await using (var context = CreateContext(connectionString))
        {
            var unitOfWork = new ControlPlaneUnitOfWork(context);
            var rollbackTarget = await context.OperatorAccounts
                .Include(account => account.RoleAssignments)
                .SingleAsync(account => account.Id == RollbackTargetId);
            var service = Service(
                new OperatorAccountRepository(context),
                new ControlPlaneInitializationRepository(context),
                new FailingAuditWriter(),
                unitOfWork);

            await Assert.That(async () => await service.RecoverAsync(
                    Request(RollbackTargetId, rollbackTarget.Revision, "postgres-rollback"),
                    CancellationToken.None))
                .Throws<InvalidOperationException>();
        }

        await using (var verification = CreateContext(connectionString))
        {
            var rollbackTarget = await verification.OperatorAccounts
                .Include(account => account.RoleAssignments)
                .SingleAsync(account => account.Id == RollbackTargetId);
            await Assert.That(rollbackTarget.Status).IsEqualTo(OperatorAccountStatus.Disabled);
            await Assert.That(rollbackTarget.IsOwner).IsFalse();
            await Assert.That(await verification.AuditEntries.CountAsync()).IsEqualTo(1);
        }
    }

    private static LastOwnerRecoveryService Service(
        IOperatorAccountRepository operators,
        IControlPlaneInitializationRepository initialization,
        IAuditWriter auditWriter,
        IUnitOfWork unitOfWork) =>
        new(
            operators,
            initialization,
            auditWriter,
            unitOfWork,
            new FixedClock(),
            new Version7UuidGenerator());

    private static RecoverLastOwnerRequest Request(Guid id, long revision, string correlationId) =>
        new(id, revision, "test@postgres", correlationId);

    private static async Task SeedAsync(ControlPlaneDbContext context)
    {
        var originalOwner = OperatorAccount.CreateInitialOwner(
            OriginalOwnerId,
            "original-owner-subject",
            Now.AddMinutes(-12));
        originalOwner.Disable(Now.AddMinutes(-11));
        var initialization = ControlPlaneInitialization.CreateOpen(Now.AddMinutes(-10));
        initialization.Close(OriginalOwnerId, Now.AddMinutes(-9));
        await context.OperatorAccounts.AddAsync(originalOwner);
        await context.ControlPlaneInitialization.AddAsync(initialization);
        await context.PartnerAccounts.AddAsync(
            PartnerAccount.Create(PartnerId, "Recovery Test Partner", Now.AddMinutes(-8)));
        await context.OperatorAccounts.AddAsync(DisabledAuditor(TargetId, "target-subject"));
        await context.SaveChangesAsync();
    }

    private static Task CreateRecoverySchemaAsync(ControlPlaneDbContext context) =>
        context.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE partner_accounts (
                id uuid PRIMARY KEY,
                display_name varchar(200) NOT NULL,
                status varchar(20) NOT NULL,
                capacity_maximum_active_customers integer NOT NULL,
                capacity_maximum_managed_instances_per_customer integer NOT NULL,
                capacity_maximum_active_operations integer NOT NULL,
                capacity_maximum_active_onboarding_per_customer integer NOT NULL,
                capacity_maximum_provider_profiles_per_customer integer NOT NULL,
                capacity_maximum_active_operations_per_deployment integer NOT NULL,
                revision bigint NOT NULL,
                created_at timestamptz NOT NULL,
                updated_at timestamptz NOT NULL
            );
            CREATE UNIQUE INDEX ux_partner_accounts_active
                ON partner_accounts (status) WHERE status = 'Active';
            CREATE TABLE operator_accounts (
                id uuid PRIMARY KEY,
                keycloak_subject varchar(200) NOT NULL UNIQUE,
                status varchar(20) NOT NULL,
                revision bigint NOT NULL,
                created_at timestamptz NOT NULL,
                updated_at timestamptz NOT NULL
            );
            CREATE TABLE operator_role_assignments (
                operator_account_id uuid NOT NULL REFERENCES operator_accounts(id) ON DELETE CASCADE,
                role varchar(32) NOT NULL,
                assigned_at timestamptz NOT NULL,
                PRIMARY KEY (operator_account_id, role)
            );
            CREATE TABLE control_plane_initialization (
                id integer PRIMARY KEY,
                is_closed boolean NOT NULL,
                closed_by_operator_account_id uuid NULL REFERENCES operator_accounts(id),
                closed_at timestamptz NULL,
                deployment_secret_credential_reference varchar(500) NOT NULL,
                revision bigint NOT NULL,
                created_at timestamptz NOT NULL,
                updated_at timestamptz NOT NULL,
                CONSTRAINT ck_control_plane_initialization_deployment_secret_reference
                    CHECK (deployment_secret_credential_reference ~ '^deployment-bootstrap:[0-9a-f]{{32}}$')
            );
            CREATE TABLE audit_entries (
                id uuid PRIMARY KEY,
                partner_account_id uuid NULL REFERENCES partner_accounts(id),
                customer_account_id uuid NULL,
                deployment_id uuid NULL,
                actor_kind varchar(30) NOT NULL,
                actor_id varchar(200) NOT NULL,
                action varchar(200) NOT NULL,
                resource_type varchar(100) NOT NULL,
                resource_id varchar(200) NOT NULL,
                outcome varchar(20) NOT NULL,
                correlation_id varchar(200) NOT NULL,
                metadata jsonb NOT NULL,
                occurred_at timestamptz NOT NULL
            );
            """);

    private static OperatorAccount DisabledAuditor(Guid id, string subject)
    {
        var account = OperatorAccount.EnrollPending(id, subject, Now.AddMinutes(-7));
        account.Activate([OperatorRole.Auditor], Now.AddMinutes(-6));
        account.Disable(Now.AddMinutes(-5));
        return account;
    }

    private static ControlPlaneDbContext CreateContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<ControlPlaneDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention()
            .Options;
        return new ControlPlaneDbContext(options);
    }

    private static async Task<string> CreateDatabaseAsync(
        string administrativeConnection,
        string databaseName)
    {
        await using var connection = new NpgsqlConnection(administrativeConnection);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"CREATE DATABASE {databaseName}";
        await command.ExecuteNonQueryAsync();
        var builder = new NpgsqlConnectionStringBuilder(administrativeConnection)
        {
            Database = databaseName
        };
        return builder.ConnectionString;
    }

    private static async Task DropDatabaseAsync(string administrativeConnection, string databaseName)
    {
        NpgsqlConnection.ClearAllPools();
        await using var connection = new NpgsqlConnection(administrativeConnection);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"DROP DATABASE IF EXISTS {databaseName} WITH (FORCE)";
        await command.ExecuteNonQueryAsync();
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }

    private sealed class Version7UuidGenerator : IUuidGenerator
    {
        public Guid New() => Guid.CreateVersion7();
    }

    private sealed class FailingAuditWriter : IAuditWriter
    {
        public Task AppendAsync(AuditEntry auditEntry, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Simulated evidence failure.");
    }
}
