// ABOUTME: Proves webhook retry, resolution, and payload retention against disposable real PostgreSQL.
// ABOUTME: Exercises the corrective migration, optimistic race fence, and identical retry identity.

using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Webhooks;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Webhooks;
using Event.ControlPlane.Persistence;
using Event.ControlPlane.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace Event.ControlPlane.Persistence.IntegrationTests;

public sealed class OutboundWebhookPublicationOperationsPostgreSqlTests
{
    private const string ConnectionVariable = "CONTROL_PLANE_TODO17_POSTGRES_TEST_CONNECTION";
    private const string LatestMigration = "20260719181011_AddWebhookPublicationOperationsAndRetention";
    private const string CorrelationMigration = "20260719190507_AddWebhookPublicationBusinessCorrelation";
    private const string PreviousMigration = "20260719010158_AddCredentialFileIntents";
    private static readonly DateTimeOffset Now = new(2026, 7, 19, 20, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Payload = Encoding.UTF8.GetBytes("{\"eventType\":\"test.safe\"}");
    private static readonly Guid PartnerId = Guid.Parse("019b1234-5701-7000-8000-000000000001");
    private static readonly Guid OperatorId = Guid.Parse("019b1234-5702-7000-8000-000000000002");

    [Test]
    public async Task RealPostgreSql_CurrentMigrationEnforcesCutoffIdempotentPurgeAndPurgedRetryConflict()
    {
        string? administrativeConnection = Environment.GetEnvironmentVariable(ConnectionVariable);
        if (string.IsNullOrWhiteSpace(administrativeConnection))
        {
            Skip.Test($"Set {ConnectionVariable} to run Todo17 PostgreSQL retention tests.");
            return;
        }

        await InDatabaseAsync(administrativeConnection, "retention", async connectionString =>
        {
            await using (var seed = CreateContext(connectionString))
            {
                await seed.Database.MigrateAsync();
                await Assert.That(await seed.Database.GetPendingMigrationsAsync()).IsEmpty();
                await AssertCurrentSchemaAsync(connectionString);
                await SeedAuthorityAsync(seed);

                var repository = new OutboundWebhookPublicationRepository(seed);
                await repository.AddAsync(
                    Published(Guid.Parse("019b1234-5703-7000-8000-000000000003"), Now.Subtract(TimeSpan.FromDays(30))),
                    Payload,
                    CancellationToken.None);
                await repository.AddAsync(
                    Published(Guid.Parse("019b1234-5704-7000-8000-000000000004"),
                        Now.Subtract(TimeSpan.FromDays(30)).AddMilliseconds(1)),
                    Payload,
                    CancellationToken.None);
                await repository.AddAsync(
                    DeadLetter(Guid.Parse("019b1234-5705-7000-8000-000000000005"),
                        Now.Subtract(TimeSpan.FromDays(40)), resolvedAt: null),
                    Payload,
                    CancellationToken.None);
                await repository.AddAsync(
                    DeadLetter(Guid.Parse("019b1234-5706-7000-8000-000000000006"),
                        Now.Subtract(TimeSpan.FromDays(40)), Now.Subtract(TimeSpan.FromDays(30))),
                    Payload,
                    CancellationToken.None);
                await seed.SaveChangesAsync();
            }

            await using (var purge = CreateContext(connectionString))
            {
                var processor = Processor(purge, new ReconcileFoundPublisher(), new FixedClock(Now));
                await Assert.That(await processor.PurgeTerminalPayloadsAsync(20, CancellationToken.None))
                    .IsEqualTo(2);
                await Assert.That(await processor.PurgeTerminalPayloadsAsync(20, CancellationToken.None))
                    .IsEqualTo(0);
            }

            await using (var verify = CreateContext(connectionString))
            {
                var publications = await verify.OutboundWebhookPublications
                    .OrderBy(publication => publication.Id)
                    .ToArrayAsync();
                await Assert.That(publications.Count(publication => publication.PayloadPurgedAt == Now))
                    .IsEqualTo(2);
                await Assert.That(publications.Single(publication =>
                        publication.Id == Guid.Parse("019b1234-5704-7000-8000-000000000004")).PayloadPurgedAt)
                    .IsNull();
                await Assert.That(publications.Single(publication =>
                        publication.Id == Guid.Parse("019b1234-5705-7000-8000-000000000005")).PayloadPurgedAt)
                    .IsNull();
                await Assert.That(publications.All(publication => publication.PayloadHash == Hash(Payload)))
                    .IsTrue();

                var purged = publications.Single(publication =>
                    publication.Id == Guid.Parse("019b1234-5706-7000-8000-000000000006"));
                await Assert.That(await new OutboundWebhookPublicationRepository(verify)
                    .GetCanonicalPayloadAsync(purged.Id, CancellationToken.None)).IsNull();
                var purgeAudits = await verify.AuditEntries
                    .Where(entry => entry.Action == "outbound-webhook.payload-purged")
                    .ToArrayAsync();
                await Assert.That(purgeAudits).Count().IsEqualTo(2);
                await Assert.That(purgeAudits.All(entry => entry.PartnerAccountId == PartnerId))
                    .IsTrue();

                CommandResult<OutboundWebhookPublicationView> retry = await Handler(verify, Now)
                    .Handle(new RetryOutboundWebhookPublicationCommand(purged.Id), CancellationToken.None);
                await Assert.That(retry.IsSuccess).IsFalse();
                await Assert.That(retry.Error!.Code).IsEqualTo("webhook_payload_purged");
            }
        });
    }

    [Test]
    public async Task RealPostgreSql_ConcurrentRetryResolveHasOneWinnerAndRetryReconcilesSameIdentity()
    {
        string? administrativeConnection = Environment.GetEnvironmentVariable(ConnectionVariable);
        if (string.IsNullOrWhiteSpace(administrativeConnection))
        {
            Skip.Test($"Set {ConnectionVariable} to run Todo17 PostgreSQL race tests.");
            return;
        }

        await InDatabaseAsync(administrativeConnection, "race", async connectionString =>
        {
            Guid raceId = Guid.Parse("019b1234-5710-7000-8000-000000000010");
            Guid retryId = Guid.Parse("019b1234-5711-7000-8000-000000000011");
            await using (var seed = CreateContext(connectionString))
            {
                await seed.Database.MigrateAsync();
                await SeedAuthorityAsync(seed);
                var repository = new OutboundWebhookPublicationRepository(seed);
                await repository.AddAsync(
                    DeadLetter(raceId, Now.AddDays(-1), resolvedAt: null),
                    Payload,
                    CancellationToken.None);
                await repository.AddAsync(
                    DeadLetter(retryId, Now.AddDays(-1), resolvedAt: null),
                    Payload,
                    CancellationToken.None);
                await seed.SaveChangesAsync();
            }

            await using (var retryContext = CreateContext(connectionString))
            await using (var resolveContext = CreateContext(connectionString))
            {
                Task<CommandResult<OutboundWebhookPublicationView>> retry = Handler(retryContext, Now)
                    .Handle(new RetryOutboundWebhookPublicationCommand(raceId), CancellationToken.None);
                Task<CommandResult<OutboundWebhookPublicationView>> resolve = Handler(resolveContext, Now)
                    .Handle(new ResolveOutboundWebhookPublicationCommand(raceId, "Reviewed and closed."),
                        CancellationToken.None);
                CommandResult<OutboundWebhookPublicationView>[] results = await Task.WhenAll(retry, resolve);

                await Assert.That(results.Count(result => result.IsSuccess)).IsEqualTo(1);
                await Assert.That(results.Count(result => !result.IsSuccess)).IsEqualTo(1);
                await Assert.That(results.Single(result => !result.IsSuccess).Error!.Code)
                    .IsIn("webhook_publication_changed", "webhook_retry_not_allowed", "webhook_resolve_not_allowed");
            }

            await using (var raceVerify = CreateContext(connectionString))
            {
                var raceAudit = await raceVerify.AuditEntries.SingleAsync(entry =>
                        entry.ResourceType == "outbound-webhook-publication"
                        && entry.ResourceId == raceId.ToString("D"));
                await Assert.That(raceAudit.PartnerAccountId).IsEqualTo(PartnerId);
            }

            string identity;
            string fingerprint;
            await using (var retry = CreateContext(connectionString))
            {
                OutboundWebhookPublication publication = await retry.OutboundWebhookPublications
                    .SingleAsync(item => item.Id == retryId);
                identity = $"{publication.EventId:D}|{publication.IdempotencyKey}";
                fingerprint = publication.PayloadHash;
                CommandResult<OutboundWebhookPublicationView> result = await Handler(retry, Now)
                    .Handle(new RetryOutboundWebhookPublicationCommand(retryId), CancellationToken.None);
                await Assert.That(result.IsSuccess).IsTrue();
            }

            var publisher = new ReconcileFoundPublisher();
            await using (var process = CreateContext(connectionString))
            {
                int processed = await Processor(process, publisher, new FixedClock(Now.AddSeconds(1)))
                    .ProcessDueAsync("task-17-worker", 10, CancellationToken.None);
                await Assert.That(processed).IsIn(1, 2);
            }

            await using (var verify = CreateContext(connectionString))
            {
                OutboundWebhookPublication publication = await verify.OutboundWebhookPublications
                    .SingleAsync(item => item.Id == retryId);
                await Assert.That(publication.Status).IsEqualTo(OutboundWebhookPublicationStatus.Published);
                await Assert.That($"{publication.EventId:D}|{publication.IdempotencyKey}").IsEqualTo(identity);
                await Assert.That(publication.PayloadHash).IsEqualTo(fingerprint);
                await Assert.That(publisher.ReconciledEventIds.Count(id => id == retryId)).IsEqualTo(1);
                await Assert.That(publisher.PublishCalls).IsEqualTo(0);
            }
        });
    }

    [Test]
    public async Task RealPostgreSql_InvalidLegacyPayloadRollsBackCorrectiveMigrationAndCleansUp()
    {
        string? administrativeConnection = Environment.GetEnvironmentVariable(ConnectionVariable);
        if (string.IsNullOrWhiteSpace(administrativeConnection))
        {
            Skip.Test($"Set {ConnectionVariable} to run Todo17 PostgreSQL migration rollback tests.");
            return;
        }

        await InDatabaseAsync(administrativeConnection, "migration_failure", async connectionString =>
        {
            await using var context = CreateContext(connectionString);
            IMigrator migrator = context.Database.GetService<IMigrator>();
            await migrator.MigrateAsync(PreviousMigration);
            await InsertInvalidLegacyPublicationAsync(context);

            await Assert.That(async () => await migrator.MigrateAsync(LatestMigration))
                .Throws<Exception>();

            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText =
                "SELECT COUNT(*) FROM information_schema.columns "
                + "WHERE table_schema = 'public' AND table_name = 'outbound_webhook_publications' "
                + "AND column_name = 'payload_purged_at'";
            await Assert.That(Convert.ToInt64(await command.ExecuteScalarAsync())).IsEqualTo(0);

            command.CommandText = "SELECT COUNT(*) FROM \"__EFMigrationsHistory\" WHERE migration_id = @migration";
            command.Parameters.AddWithValue("migration", LatestMigration);
            await Assert.That(Convert.ToInt64(await command.ExecuteScalarAsync())).IsEqualTo(0);
        });
    }

    [Test]
    public async Task RealPostgreSql_BusinessCorrelationBackfillsFromCanonicalEnvelope()
    {
        string? administrativeConnection = Environment.GetEnvironmentVariable(ConnectionVariable);
        if (string.IsNullOrWhiteSpace(administrativeConnection))
        {
            Skip.Test($"Set {ConnectionVariable} to run Todo18 PostgreSQL correlation tests.");
            return;
        }

        await InDatabaseAsync(administrativeConnection, "correlation_backfill", async connectionString =>
        {
            await using var context = CreateContext(connectionString);
            IMigrator migrator = context.Database.GetService<IMigrator>();
            await migrator.MigrateAsync(LatestMigration);
            await SeedAuthorityAsync(context);
            Guid publicationId = Guid.Parse("019b1234-5730-7000-8000-000000000030");
            await InsertLegacyPublicationAsync(
                context,
                publicationId,
                "{\"correlationId\":\"business-correlation\"}");

            await migrator.MigrateAsync(CorrelationMigration);

            OutboundWebhookPublication publication = await context.OutboundWebhookPublications
                .SingleAsync(item => item.Id == publicationId);
            await Assert.That(publication.CorrelationId).IsEqualTo("business-correlation");
            await Assert.That(publication.TraceParent).IsNull();
        });
    }

    [Test]
    public async Task RealPostgreSql_AbsentOrOversizedCorrelationRollsBackCorrectiveMigration()
    {
        string? administrativeConnection = Environment.GetEnvironmentVariable(ConnectionVariable);
        if (string.IsNullOrWhiteSpace(administrativeConnection))
        {
            Skip.Test($"Set {ConnectionVariable} to run Todo18 PostgreSQL correlation tests.");
            return;
        }

        foreach ((string suffix, string payload) in new[]
                 {
                     ("absent", "{}"),
                     ("oversized", $"{{\"correlationId\":\"{new string('x', 201)}\"}}")
                 })
        {
            await InDatabaseAsync(administrativeConnection, $"correlation_{suffix}", async connectionString =>
            {
                await using (var context = CreateContext(connectionString))
                {
                    IMigrator migrator = context.Database.GetService<IMigrator>();
                    await migrator.MigrateAsync(LatestMigration);
                    await SeedAuthorityAsync(context);
                    await InsertLegacyPublicationAsync(context, Guid.CreateVersion7(), payload);
                    await Assert.That(async () => await migrator.MigrateAsync(CorrelationMigration))
                        .Throws<Exception>();
                }

                await using var connection = new NpgsqlConnection(connectionString);
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                command.CommandText =
                    "SELECT COUNT(*) FROM information_schema.columns "
                    + "WHERE table_schema = 'public' AND table_name = 'outbound_webhook_publications' "
                    + "AND column_name = 'correlation_id'";
                await Assert.That(Convert.ToInt64(await command.ExecuteScalarAsync())).IsEqualTo(0);
                command.CommandText =
                    "SELECT COUNT(*) FROM \"__EFMigrationsHistory\" WHERE migration_id = @migration";
                command.Parameters.AddWithValue("migration", CorrelationMigration);
                await Assert.That(Convert.ToInt64(await command.ExecuteScalarAsync())).IsEqualTo(0);
            });
        }
    }

    private static async Task AssertCurrentSchemaAsync(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT is_nullable FROM information_schema.columns "
            + "WHERE table_schema = 'public' AND table_name = 'outbound_webhook_publications' "
            + "AND column_name = 'canonical_payload'";
        await Assert.That(await command.ExecuteScalarAsync()).IsEqualTo("YES");
        command.CommandText =
            "SELECT is_nullable FROM information_schema.columns "
            + "WHERE table_schema = 'public' AND table_name = 'outbound_webhook_publications' "
            + "AND column_name = 'correlation_id'";
        await Assert.That(await command.ExecuteScalarAsync()).IsEqualTo("NO");
        command.CommandText =
            "SELECT COUNT(*) FROM pg_constraint WHERE conname IN "
            + "('ck_outbound_webhook_publications_payload_integrity', "
            + "'ck_outbound_webhook_publications_resolution', "
            + "'ck_outbound_webhook_publications_correlation', "
            + "'ck_outbound_webhook_publications_trace_parent', "
            + "'fk_webhook_publications_resolved_operator')";
        await Assert.That(Convert.ToInt64(await command.ExecuteScalarAsync())).IsEqualTo(5);
    }

    private static async Task InsertInvalidLegacyPublicationAsync(ControlPlaneDbContext context)
    {
        await context.Database.ExecuteSqlRawAsync(
            """
            ALTER TABLE outbound_webhook_publications
                DROP CONSTRAINT ck_outbound_webhook_publications_payload_integrity;
            ALTER TABLE outbound_webhook_publications
                ALTER COLUMN canonical_payload DROP NOT NULL;
            ALTER TABLE outbound_webhook_publications
                ADD CONSTRAINT ck_outbound_webhook_publications_payload_integrity
                CHECK (canonical_payload IS NULL OR (
                    payload_length = octet_length(canonical_payload)
                    AND payload_hash = encode(sha256(canonical_payload), 'hex')));
            INSERT INTO partner_accounts (
                id, display_name, status,
                capacity_maximum_active_customers,
                capacity_maximum_managed_instances_per_customer,
                capacity_maximum_active_operations,
                capacity_maximum_active_onboarding_per_customer,
                capacity_maximum_provider_profiles_per_customer,
                capacity_maximum_active_operations_per_deployment,
                revision, created_at, updated_at)
            VALUES (
                '019b1234-5720-7000-8000-000000000020', 'Task 17 migration', 'Active',
                100, 10, 100, 10, 10, 10, 1,
                '2026-07-19T10:00:00Z', '2026-07-19T10:00:00Z');
            INSERT INTO outbound_webhook_publications (
                id, partner_account_id, customer_account_id, owner_type, owner_id,
                idempotency_key, event_type, schema_version, canonical_payload,
                payload_hash, payload_length, status, attempt_count, claim_owner,
                claimed_at, claim_expires_at, occurred_at, created_at, last_attempt_at,
                next_attempt_at, ambiguous_since_at, reconcile_until,
                provider_application_reference, provider_message_reference, failure_code,
                published_at, dead_lettered_at)
            VALUES (
                '019b1234-5721-7000-8000-000000000021',
                '019b1234-5720-7000-8000-000000000020', NULL, 'test-owner',
                '019b1234-5722-7000-8000-000000000022', 'task-17-invalid', 'test.safe',
                1, NULL, '0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef',
                25, 'Pending', 0, NULL, NULL, NULL,
                '2026-07-19T10:00:00Z', '2026-07-19T10:00:00Z', NULL, NULL, NULL, NULL,
                NULL, NULL, NULL, NULL, NULL);
            """);
    }

    private static async Task SeedAuthorityAsync(ControlPlaneDbContext context)
    {
        await context.PartnerAccounts.AddAsync(PartnerAccount.Create(PartnerId, "Task 17 partner", Now.AddDays(-60)));
        await context.OperatorAccounts.AddAsync(
            OperatorAccount.CreateInitialOwner(OperatorId, "task-17-operator", Now.AddDays(-60)));
        await context.SaveChangesAsync();
    }

    private static async Task InsertLegacyPublicationAsync(
        ControlPlaneDbContext context,
        Guid publicationId,
        string json)
    {
        byte[] payload = Encoding.UTF8.GetBytes(json);
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO outbound_webhook_publications (
                 id, partner_account_id, customer_account_id, owner_type, owner_id,
                 idempotency_key, event_type, schema_version, canonical_payload,
                 payload_hash, payload_length, status, attempt_count, claim_owner,
                 claimed_at, claim_expires_at, occurred_at, created_at, last_attempt_at,
                 next_attempt_at, ambiguous_since_at, reconcile_until,
                 provider_application_reference, provider_message_reference, failure_code,
                 published_at, dead_lettered_at, payload_purged_at, resolution_reason,
                 resolved_at, resolved_by_operator_account_id)
             VALUES (
                 {publicationId}, {PartnerId}, NULL, 'test-owner',
                 {Guid.Parse("019b1234-5722-7000-8000-000000000022")}, {publicationId.ToString("D")},
                 'test.safe', 1, {payload}, {Hash(payload)}, {payload.Length}, 'Pending', 0,
                 NULL, NULL, NULL, {Now}, {Now}, NULL, NULL, NULL, NULL, NULL, NULL, NULL,
                 NULL, NULL, NULL, NULL, NULL, NULL)
             """);
    }

    private static OutboundWebhookPublication Published(Guid id, DateTimeOffset publishedAt)
    {
        OutboundWebhookPublication publication = Create(id, publishedAt.AddMinutes(-1));
        ClaimAndBegin(publication, publishedAt.AddSeconds(-2));
        publication.MarkPublishAcceptancePending(
            "task-17-seed", "app_task17", publishedAt.AddSeconds(-1), publishedAt.AddHours(12));
        publication.MarkPublished("task-17-seed", "app_task17", $"msg_{id:N}", publishedAt);
        return publication;
    }

    private static OutboundWebhookPublication DeadLetter(
        Guid id,
        DateTimeOffset deadLetteredAt,
        DateTimeOffset? resolvedAt)
    {
        OutboundWebhookPublication publication = Create(id, deadLetteredAt.AddMinutes(-1));
        ClaimAndBegin(publication, deadLetteredAt.AddSeconds(-2));
        publication.MarkPublishAcceptancePending(
            "task-17-seed", "app_task17", deadLetteredAt.AddSeconds(-1), deadLetteredAt.AddHours(12));
        publication.MarkDeadLettered("task-17-seed", "provider-rejected", deadLetteredAt);
        if (resolvedAt is { } resolution)
        {
            publication.Resolve(OperatorId, "Reviewed and closed.", resolution);
        }

        return publication;
    }

    private static OutboundWebhookPublication Create(Guid id, DateTimeOffset occurredAt) =>
        OutboundWebhookPublication.Create(
            id,
            PartnerId,
            null,
            "test-owner",
            Guid.Parse("019b1234-5722-7000-8000-000000000022"),
            $"task-17:{id:N}",
            "test.safe",
            1,
            Hash(Payload),
            Payload.Length,
            $"task-17:{id:N}",
            null,
            occurredAt);

    private static void ClaimAndBegin(OutboundWebhookPublication publication, DateTimeOffset claimedAt)
    {
        if (!publication.TryClaim("task-17-seed", claimedAt, TimeSpan.FromMinutes(2)))
        {
            throw new InvalidOperationException("Task 17 publication could not be seeded.");
        }

        publication.BeginAttempt("task-17-seed", claimedAt);
    }

    private static OutboundWebhookPublicationProcessor Processor(
        ControlPlaneDbContext context,
        ISvixMessagePublisher publisher,
        IClock clock) =>
        new(
            new OutboundWebhookPublicationRepository(context),
            new PartnerWebhookApplicationRepository(context),
            publisher,
            new ControlPlaneUnitOfWork(context),
            new AuditEntryRepository(context),
            new Version7UuidGenerator(),
            clock);

    private static OutboundWebhookPublicationCommandHandler Handler(
        ControlPlaneDbContext context,
        DateTimeOffset now) =>
        new(
            new HumanActor(),
            new RequestContext(),
            new PartnerAccountRepository(context),
            new OutboundWebhookPublicationRepository(context),
            new ControlPlaneUnitOfWork(context),
            new AuditEntryRepository(context),
            new Version7UuidGenerator(),
            new FixedClock(now));

    private static string Hash(byte[] payload) =>
        Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();

    private static ControlPlaneDbContext CreateContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<ControlPlaneDbContext>();
        PersistenceServicesRegistration.ConfigureDatabase(options, connectionString);
        return new ControlPlaneDbContext(options.Options);
    }

    private static async Task InDatabaseAsync(
        string administrativeConnection,
        string suffix,
        Func<string, Task> test)
    {
        string databaseName = $"task17_webhook_{suffix}_{Guid.CreateVersion7():N}";
        string connectionString = await CreateDatabaseAsync(administrativeConnection, databaseName);
        try
        {
            await test(connectionString);
        }
        finally
        {
            await DropDatabaseAsync(administrativeConnection, databaseName);
        }
    }

    private static async Task<string> CreateDatabaseAsync(string administrativeConnection, string databaseName)
    {
        await using var connection = new NpgsqlConnection(administrativeConnection);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"CREATE DATABASE \"{databaseName}\"";
        await command.ExecuteNonQueryAsync();
        return new NpgsqlConnectionStringBuilder(administrativeConnection) { Database = databaseName }.ToString();
    }

    private static async Task DropDatabaseAsync(string administrativeConnection, string databaseName)
    {
        if (!databaseName.StartsWith("task17_webhook_", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Refusing to drop a database outside the task-17 namespace.");
        }

        await using var connection = new NpgsqlConnection(administrativeConnection);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE)";
        await command.ExecuteNonQueryAsync();
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }

    private sealed class Version7UuidGenerator : IUuidGenerator
    {
        public Guid New() => Guid.CreateVersion7();
    }

    private sealed class RequestContext : IRequestContext
    {
        public string CorrelationId => "task-17-correlation";
    }

    private sealed class HumanActor : ICurrentActor
    {
        public bool IsAuthenticated => true;
        public CurrentActorKind Kind => CurrentActorKind.HumanOperator;
        public string Subject => "task-17-operator";
        public Guid? PartnerAccountId => PartnerId;
        public IReadOnlySet<string> Roles { get; } = new HashSet<string>(StringComparer.Ordinal) { "Owner" };
        public IReadOnlySet<string> Scopes { get; } = new HashSet<string>(StringComparer.Ordinal);
        public Guid? SupportGrantId => null;
        public Guid? OperatorAccountId => OperatorId;
        public OperatorAccountStatus? OperatorStatus => OperatorAccountStatus.Active;
    }

    private sealed class ReconcileFoundPublisher : ISvixMessagePublisher
    {
        public int PublishCalls { get; private set; }
        public int ReconcileCalls { get; private set; }
        public List<Guid> ReconciledEventIds { get; } = [];

        public Task<SvixPublishResult> PublishAsync(
            SvixPublishRequest request,
            CancellationToken cancellationToken)
        {
            PublishCalls++;
            throw new InvalidOperationException("Operator retry must reconcile before publish.");
        }

        public Task<SvixReconciliationResult> ReconcileAsync(
            SvixReconcileRequest request,
            CancellationToken cancellationToken)
        {
            ReconcileCalls++;
            ReconciledEventIds.Add(request.EventId);
            return Task.FromResult(new SvixReconciliationResult(
                SvixReconciliationOutcome.Found,
                "msg_task17_reconciled",
                null));
        }

        public Task<SvixApplicationResult> EnsureApplicationAsync(
            SvixEnsureApplicationRequest request,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<SvixPortalAccessResult> CreatePortalAccessAsync(
            SvixPortalAccessRequest request,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
