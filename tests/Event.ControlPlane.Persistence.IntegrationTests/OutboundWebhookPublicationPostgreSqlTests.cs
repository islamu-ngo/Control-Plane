// ABOUTME: Verifies outbound webhook publication persistence against the EF model and real PostgreSQL.
// ABOUTME: Proves canonical-byte integrity, uniqueness, optimistic claims, and opaque application mapping.

using Microsoft.EntityFrameworkCore.Infrastructure;
using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Webhooks;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Webhooks;
using Event.ControlPlane.Persistence.Configurations;
using Event.ControlPlane.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Npgsql;

namespace Event.ControlPlane.Persistence.IntegrationTests;

public sealed class OutboundWebhookPublicationPostgreSqlTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 15, 20, 0, 0, TimeSpan.Zero);
    private static readonly Guid EventId = Guid.Parse("019b1234-5601-7000-8000-000000000001");
    private static readonly Guid StaleOwnerEventId = Guid.Parse("019b1234-5606-7000-8000-000000000006");
    private static readonly Guid PartnerId = Guid.Parse("019b1234-5602-7000-8000-000000000002");
    private static readonly Guid OwnerId = Guid.Parse("019b1234-5603-7000-8000-000000000003");
    private static readonly byte[] Payload = Encoding.UTF8.GetBytes("{\"eventType\":\"client_onboarding.accepted\"}");

    [Test]
    public async Task Model_EnforcesPublicationBytesUniquenessIndexesAndOpaqueApplicationMapping()
    {
        await using var context = CreateContext(
            "Host=127.0.0.1;Port=5432;Database=unused;Username=unused;Password=unused");
        var model = context.GetService<IDesignTimeModel>().Model;
        var publication = model.FindEntityType(typeof(OutboundWebhookPublication));
        var application = model.FindEntityType(typeof(PartnerWebhookApplication));

        await Assert.That(publication).IsNotNull();
        await Assert.That(application).IsNotNull();
        IProperty? canonicalPayload = publication!.FindProperty(
            OutboundWebhookPublicationConfiguration.CanonicalPayloadPropertyName);
        await Assert.That(canonicalPayload).IsNotNull();
        await Assert.That(canonicalPayload!.IsNullable).IsTrue();
        await Assert.That(publication.FindProperty(nameof(OutboundWebhookPublication.PayloadPurgedAt)))
            .IsNotNull();
        await Assert.That(publication.FindProperty(nameof(OutboundWebhookPublication.ResolutionReason))!
            .GetMaxLength()).IsEqualTo(OutboundWebhookPublication.MaximumResolutionReasonLength);
        await Assert.That(publication.FindProperty(nameof(OutboundWebhookPublication.CorrelationId))!
            .GetMaxLength()).IsEqualTo(OutboundWebhookPublication.MaximumCorrelationIdLength);
        await Assert.That(publication.FindProperty(nameof(OutboundWebhookPublication.CorrelationId))!.IsNullable)
            .IsFalse();
        await Assert.That(publication.FindProperty(nameof(OutboundWebhookPublication.TraceParent))!
            .GetMaxLength()).IsEqualTo(OutboundWebhookPublication.MaximumTraceParentLength);
        await Assert.That(publication.GetForeignKeys().Select(foreignKey => foreignKey.GetConstraintName()))
            .Contains("fk_webhook_publications_resolved_operator");
        await Assert.That(publication.GetIndexes().Select(index => index.GetDatabaseName()))
            .Contains("ux_outbound_webhook_publications_owner_idempotency");
        await Assert.That(publication.GetIndexes().Select(index => index.GetDatabaseName()))
            .Contains("ix_outbound_webhook_publications_due");
        await Assert.That(publication.GetIndexes().Select(index => index.GetDatabaseName()))
            .Contains("ix_outbound_webhook_publications_reconcile");
        await Assert.That(publication.GetCheckConstraints().Select(check => check.Name))
            .Contains("ck_outbound_webhook_publications_payload_integrity");
        await Assert.That(publication.GetCheckConstraints().Select(check => check.Name))
            .Contains("ck_outbound_webhook_publications_resolution");
        await Assert.That(publication.GetCheckConstraints().Select(check => check.Name))
            .Contains("ck_outbound_webhook_publications_correlation");
        await Assert.That(publication.GetCheckConstraints().Select(check => check.Name))
            .Contains("ck_outbound_webhook_publications_trace_parent");
        string payloadIntegritySql = publication.GetCheckConstraints()
            .Single(check => check.Name == "ck_outbound_webhook_publications_payload_integrity")
            .Sql;
        await Assert.That(payloadIntegritySql).Contains("canonical_payload IS NULL");
        await Assert.That(payloadIntegritySql).Contains("payload_purged_at IS NOT NULL");
        await Assert.That(payloadIntegritySql).Contains("status = 'Published'");
        await Assert.That(payloadIntegritySql).Contains("status = 'DeadLettered'");
        await Assert.That(application!.GetIndexes().Count(index => index.IsUnique)).IsEqualTo(2);

        var repositoryMethods = typeof(IOutboundWebhookPublicationRepository)
            .GetMethods()
            .Select(method => method.Name)
            .ToArray();
        await Assert.That(repositoryMethods).Contains("ListDueAsync");
        await Assert.That(repositoryMethods).Contains("ListAmbiguousDueAsync");
        await Assert.That(repositoryMethods).Contains("TryClaimAsync");
        await Assert.That(typeof(PartnerWebhookApplication).GetMembers().Select(member => member.Name))
            .DoesNotContain("Endpoint");
    }

    [Test]
    public async Task RealPostgreSql_ProtectsCanonicalBytesAndClaimsPublicationExactlyOnce()
    {
        var administrativeConnection = Environment.GetEnvironmentVariable(
            "CONTROL_PLANE_POSTGRES_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(administrativeConnection))
        {
            Skip.Test("Set CONTROL_PLANE_POSTGRES_TEST_CONNECTION to run real PostgreSQL publication tests.");
            return;
        }

        var databaseName = $"cp_publication_{Guid.CreateVersion7():N}";
        var connectionString = await CreateDatabaseAsync(administrativeConnection, databaseName);
        try
        {
            await AssertPublicationPersistenceAsync(connectionString);
        }
        finally
        {
            await DropDatabaseAsync(administrativeConnection, databaseName);
        }
    }

    [Test]
    public async Task RealPostgreSql_CommitsAndRollsBackBusinessStateWithPublication()
    {
        var administrativeConnection = Environment.GetEnvironmentVariable(
            "CONTROL_PLANE_POSTGRES_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(administrativeConnection))
        {
            Skip.Test("Set CONTROL_PLANE_POSTGRES_TEST_CONNECTION to run real PostgreSQL transaction tests.");
            return;
        }

        var databaseName = $"cp_publication_transaction_{Guid.CreateVersion7():N}";
        var connectionString = await CreateDatabaseAsync(administrativeConnection, databaseName);
        try
        {
            await AssertAtomicBusinessCommitAsync(connectionString);
        }
        finally
        {
            await DropDatabaseAsync(administrativeConnection, databaseName);
        }
    }

    private static async Task AssertPublicationPersistenceAsync(string connectionString)
    {
        await using (var context = CreateContext(connectionString))
        {
            await CreateSchemaAsync(context);
            var applicationRepository = new PartnerWebhookApplicationRepository(context);
            IOutboundWebhookPublicationRepository publicationRepository =
                new OutboundWebhookPublicationRepository(context);
            await applicationRepository.AddAsync(
                PartnerWebhookApplication.Create(
                    Guid.Parse("019b1234-5604-7000-8000-000000000004"),
                    PartnerId,
                    "app_opaque",
                    Now),
                CancellationToken.None);
            await publicationRepository.AddAsync(CreatePublication(), Payload, CancellationToken.None);
            await context.SaveChangesAsync();

            await Assert.That(await publicationRepository.GetCanonicalPayloadAsync(
                EventId,
                CancellationToken.None)).IsEquivalentTo(Payload);
            await Assert.That(await publicationRepository.ListDueAsync(
                Now,
                10,
                CancellationToken.None)).Count().IsEqualTo(1);
        }

        await AssertUniqueIdempotencyAsync(connectionString);
        await AssertCanonicalHashConstraintAsync(connectionString);
        await AssertStaleOwnerSettlementIsFencedAsync(connectionString);
        await AssertOptimisticClaimAndReconcileAsync(connectionString);
    }

    private static async Task AssertAtomicBusinessCommitAsync(string connectionString)
    {
        var partnerId = Guid.Parse("019b1234-5710-7000-8000-000000000010");
        await using (var seedContext = CreateContext(connectionString))
        {
            await CreateSchemaAsync(seedContext);
            await seedContext.PartnerAccounts.AddAsync(PartnerAccount.Create(partnerId, "Before", Now));
            await seedContext.SaveChangesAsync();
        }

        var (order, accepted) = CreateOrder(partnerId);
        await using (var commitContext = CreateContext(connectionString))
        {
            var unitOfWork = new ControlPlaneUnitOfWork(commitContext);
            var enqueuer = new ControlPlaneWebhookPublicationEnqueuer(
                new OutboundWebhookPublicationRepository(commitContext));
            var partner = await commitContext.PartnerAccounts.SingleAsync();
            await unitOfWork.ExecuteInTransactionAsync(
                async cancellationToken =>
                {
                    partner.Rename("Committed", Now.AddMinutes(1));
                    var first = await enqueuer.EnqueueAsync(order, accepted, cancellationToken);
                    var duplicate = await enqueuer.EnqueueAsync(order, accepted, cancellationToken);
                    if (first != duplicate)
                    {
                        throw new InvalidOperationException("Duplicate event identity changed.");
                    }
                },
                CancellationToken.None);
        }

        await using (var verifyContext = CreateContext(connectionString))
        {
            await Assert.That((await verifyContext.PartnerAccounts.SingleAsync()).DisplayName)
                .IsEqualTo("Committed");
            await Assert.That(await verifyContext.OutboundWebhookPublications.CountAsync())
                .IsEqualTo(1);
        }

        var failedEvent = CreateFailedEvent(order);
        await using (var rollbackContext = CreateContext(connectionString))
        {
            var unitOfWork = new ControlPlaneUnitOfWork(rollbackContext);
            var enqueuer = new ControlPlaneWebhookPublicationEnqueuer(
                new OutboundWebhookPublicationRepository(rollbackContext));
            var partner = await rollbackContext.PartnerAccounts.SingleAsync();
            await Assert.That(async () => await unitOfWork.ExecuteInTransactionAsync(
                    async cancellationToken =>
                    {
                        partner.Rename("Rolled back", Now.AddMinutes(2));
                        await enqueuer.EnqueueAsync(order, failedEvent, cancellationToken);
                        throw new InvalidOperationException("rollback");
                    },
                    CancellationToken.None))
                .Throws<InvalidOperationException>();
        }

        await using var finalContext = CreateContext(connectionString);
        await Assert.That((await finalContext.PartnerAccounts.SingleAsync()).DisplayName)
            .IsEqualTo("Committed");
        await Assert.That(await finalContext.OutboundWebhookPublications.CountAsync())
            .IsEqualTo(1);
    }

    private static (ClientOnboardingOrder Order, ClientOnboardingOrderEvent Event) CreateOrder(
        Guid partnerId)
    {
        var order = ClientOnboardingOrder.Create(
            Guid.Parse("019b1234-5711-7000-8000-000000000011"),
            partnerId,
            Guid.Parse("019b1234-5712-7000-8000-000000000012"),
            "erp",
            "private-reference",
            ClientFulfillmentSelection.Create(
                ClientFulfillmentMode.DedicatedInstance,
                EventDeploymentMode.SingleTenant,
                InfrastructurePlacement.DedicatedServer,
                null),
            Guid.Parse("019b1234-5713-7000-8000-000000000013"),
            new ClientOnboardingExecutionBinding(
                Guid.Parse("019b1234-5714-7000-8000-000000000014"),
                new string('b', 64),
                new string('c', 64),
                new string('d', 64),
                Guid.Parse("019b1234-5715-7000-8000-000000000015"),
                Guid.Parse("019b1234-5716-7000-8000-000000000016"),
                1,
                new string('e', 64),
                new string('f', 64)),
            new string('a', 64),
            "partner-machine",
            Now);
        order.AppendEvent(
            Guid.Parse("019b1234-5717-7000-8000-000000000017"),
            ClientOnboardingOrderEventKind.Created,
            "partner-machine",
            "correlation-transaction",
            null,
            null,
            Now);
        order.MarkPreviewed(Now);
        order.AwaitApproval(Now);
        order.AppendEvent(
            Guid.Parse("019b1234-5718-7000-8000-000000000018"),
            ClientOnboardingOrderEventKind.AwaitingApproval,
            "partner-machine",
            "correlation-transaction",
            null,
            null,
            Now);
        return (order, order.Events[^1]);
    }

    private static ClientOnboardingOrderEvent CreateFailedEvent(ClientOnboardingOrder order)
    {
        order.Fail(Now.AddMinutes(2));
        order.AppendEvent(
            Guid.Parse("019b1234-5719-7000-8000-000000000019"),
            ClientOnboardingOrderEventKind.Failed,
            "processor",
            "correlation-transaction",
            null,
            "provider-failed",
            Now.AddMinutes(2));
        return order.Events[^1];
    }

    private static async Task AssertUniqueIdempotencyAsync(string connectionString)
    {
        await using var context = CreateContext(connectionString);
        IOutboundWebhookPublicationRepository repository = new OutboundWebhookPublicationRepository(context);
        var duplicate = OutboundWebhookPublication.Create(
            Guid.Parse("019b1234-5605-7000-8000-000000000005"),
            PartnerId,
            null,
            "client_onboarding_order",
            OwnerId,
            "onboarding-event:1",
            "client_onboarding.accepted",
            1,
            Hash(Payload),
            Payload.Length,
            "correlation-duplicate",
            null,
            Now.AddSeconds(1));
        await repository.AddAsync(duplicate, Payload, CancellationToken.None);

        await Assert.That(async () => await context.SaveChangesAsync())
            .Throws<DbUpdateException>();
    }

    private static async Task AssertCanonicalHashConstraintAsync(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE outbound_webhook_publications SET canonical_payload = '{}'::bytea WHERE id = @id";
        command.Parameters.AddWithValue("id", EventId);
        await Assert.That(async () => await command.ExecuteNonQueryAsync())
            .Throws<PostgresException>();
    }

    private static async Task AssertOptimisticClaimAndReconcileAsync(string connectionString)
    {
        await using var firstContext = CreateContext(connectionString);
        await using var secondContext = CreateContext(connectionString);
        IOutboundWebhookPublicationRepository firstRepository =
            new OutboundWebhookPublicationRepository(firstContext);
        IOutboundWebhookPublicationRepository secondRepository =
            new OutboundWebhookPublicationRepository(secondContext);
        var claims = await Task.WhenAll(
            firstRepository.TryClaimAsync(
                EventId,
                "worker-one",
                Now,
                OutboundWebhookPublicationProcessor.ClaimLease,
                CancellationToken.None),
            secondRepository.TryClaimAsync(
                EventId,
                "worker-two",
                Now,
                OutboundWebhookPublicationProcessor.ClaimLease,
                CancellationToken.None));
        await Assert.That(claims.Count(claim => claim is not null)).IsEqualTo(1);

        await using (var earlyContext = CreateContext(connectionString))
        {
            IOutboundWebhookPublicationRepository earlyRepository =
                new OutboundWebhookPublicationRepository(earlyContext);
            OutboundWebhookPublication? early = await earlyRepository.TryClaimAsync(
                EventId,
                "early-reconciler",
                Now.Add(OutboundWebhookPublicationProcessor.ClaimLease).AddTicks(-1),
                OutboundWebhookPublicationProcessor.ClaimLease,
                CancellationToken.None);
            await Assert.That(early).IsNull();
        }

        await using var reconcileContext = CreateContext(connectionString);
        IOutboundWebhookPublicationRepository reconcileRepository =
            new OutboundWebhookPublicationRepository(reconcileContext);
        DateTimeOffset reclaimedAt = Now.Add(OutboundWebhookPublicationProcessor.ClaimLease);
        DateTimeOffset reconcileUntil =
            SvixAmbiguousAcceptanceContract.GetReconcileUntil(reclaimedAt);
        var claimed = await reconcileRepository.TryClaimAsync(
            EventId,
            "reconciler",
            reclaimedAt,
            OutboundWebhookPublicationProcessor.ClaimLease,
            CancellationToken.None);
        await Assert.That(claimed).IsNotNull();
        claimed!.BeginAttempt("reconciler", reclaimedAt);
        claimed.MarkPublishAcceptancePending(
            "reconciler",
            "app_opaque",
            reclaimedAt,
            reconcileUntil);
        await reconcileContext.SaveChangesAsync();

        await using (var expiredMarkedContext = CreateContext(connectionString))
        {
            IOutboundWebhookPublicationRepository expiredMarkedRepository =
                new OutboundWebhookPublicationRepository(expiredMarkedContext);
            await Assert.That(await expiredMarkedRepository.ListAmbiguousDueAsync(
                reclaimedAt.Add(OutboundWebhookPublicationProcessor.ClaimLease),
                1,
                CancellationToken.None)).Count().IsEqualTo(1);
            await Assert.That(await expiredMarkedRepository.ListDueAsync(
                reclaimedAt.Add(OutboundWebhookPublicationProcessor.ClaimLease),
                1,
                CancellationToken.None)).IsEmpty();
        }

        await using (var markedContext = CreateContext(connectionString))
        {
            var marked = await markedContext.OutboundWebhookPublications
                .SingleAsync(publication => publication.Id == EventId);
            await Assert.That(marked.Status).IsEqualTo(OutboundWebhookPublicationStatus.Claimed);
            await Assert.That(marked.AmbiguousSinceAt).IsEqualTo(reclaimedAt);
            await Assert.That(marked.ReconcileUntil).IsEqualTo(reconcileUntil);
            marked.MarkAmbiguous(
                "reconciler",
                "app_opaque",
                "provider-acceptance-ambiguous",
                reclaimedAt.AddSeconds(1),
                reclaimedAt.AddMinutes(1),
                reconcileUntil);
            await markedContext.SaveChangesAsync();
        }

        await Assert.That(await reconcileRepository.ListAmbiguousDueAsync(
            reclaimedAt.AddMinutes(1),
            10,
            CancellationToken.None)).Count().IsEqualTo(1);
        await Assert.That(await reconcileRepository.ListAmbiguousDueAsync(
            reconcileUntil,
            10,
            CancellationToken.None)).Count().IsEqualTo(1);
    }

    private static async Task AssertStaleOwnerSettlementIsFencedAsync(string connectionString)
    {
        await using (var seedContext = CreateContext(connectionString))
        {
            IOutboundWebhookPublicationRepository seedRepository =
                new OutboundWebhookPublicationRepository(seedContext);
            await seedRepository.AddAsync(
                CreateStaleOwnerPublication(),
                Payload,
                CancellationToken.None);
            await seedContext.SaveChangesAsync();
        }

        await using var staleContext = CreateContext(connectionString);
        IOutboundWebhookPublicationRepository staleRepository =
            new OutboundWebhookPublicationRepository(staleContext);
        OutboundWebhookPublication? stale = await staleRepository.TryClaimAsync(
            StaleOwnerEventId,
            "stale-owner",
            Now,
            OutboundWebhookPublicationProcessor.ClaimLease,
            CancellationToken.None);
        await Assert.That(stale).IsNotNull();
        stale!.BeginAttempt("stale-owner", Now);
        stale.MarkPublishAcceptancePending(
            "stale-owner",
            "app_opaque",
            Now,
            Now.AddHours(12));
        await staleContext.SaveChangesAsync();

        await using (var currentContext = CreateContext(connectionString))
        {
            IOutboundWebhookPublicationRepository currentRepository =
                new OutboundWebhookPublicationRepository(currentContext);
            DateTimeOffset reclaimedAt = Now.Add(OutboundWebhookPublicationProcessor.ClaimLease);
            OutboundWebhookPublication? current = await currentRepository.TryClaimAsync(
                StaleOwnerEventId,
                "current-owner",
                reclaimedAt,
                OutboundWebhookPublicationProcessor.ClaimLease,
                CancellationToken.None);
            await Assert.That(current).IsNotNull();
            current!.BeginAttempt("current-owner", reclaimedAt);
            current.MarkPublished(
                "current-owner",
                "app_opaque",
                "msg_current",
                reclaimedAt);
            await currentContext.SaveChangesAsync();
        }

        stale.MarkPublished(
            "stale-owner",
            "app_opaque",
            "msg_stale",
            Now.AddSeconds(30));
        await Assert.That(async () => await staleContext.SaveChangesAsync())
            .Throws<DbUpdateConcurrencyException>();

        await using var verifyContext = CreateContext(connectionString);
        OutboundWebhookPublication persisted = await verifyContext.OutboundWebhookPublications
            .SingleAsync(publication => publication.Id == StaleOwnerEventId);
        await Assert.That(persisted.Status).IsEqualTo(OutboundWebhookPublicationStatus.Published);
        await Assert.That(persisted.ProviderMessageReference).IsEqualTo("msg_current");
    }

    private static OutboundWebhookPublication CreatePublication() =>
        OutboundWebhookPublication.Create(
            EventId,
            PartnerId,
            null,
            "client_onboarding_order",
            OwnerId,
            "onboarding-event:1",
            "client_onboarding.accepted",
            1,
            Hash(Payload),
            Payload.Length,
            "correlation-publication",
            null,
            Now);

    private static OutboundWebhookPublication CreateStaleOwnerPublication() =>
        OutboundWebhookPublication.Create(
            StaleOwnerEventId,
            PartnerId,
            null,
            "client_onboarding_order",
            OwnerId,
            "stale-owner:1",
            "client_onboarding.accepted",
            1,
            Hash(Payload),
            Payload.Length,
            "correlation-stale-owner",
            null,
            Now);

    private static string Hash(byte[] payload) =>
        Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();

    private static ControlPlaneDbContext CreateContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<ControlPlaneDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention()
            .Options;
        return new ControlPlaneDbContext(options);
    }

    private static Task CreateSchemaAsync(ControlPlaneDbContext context) =>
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
            CREATE TABLE partner_webhook_applications (
                id uuid PRIMARY KEY,
                partner_account_id uuid NOT NULL,
                provider_application_reference varchar(200) NOT NULL,
                created_at timestamptz NOT NULL,
                CONSTRAINT ux_partner_webhook_applications_partner UNIQUE (partner_account_id),
                CONSTRAINT ux_partner_webhook_applications_provider_reference UNIQUE (provider_application_reference)
            );
            CREATE TABLE outbound_webhook_publications (
                id uuid PRIMARY KEY,
                partner_account_id uuid NOT NULL,
                customer_account_id uuid NULL,
                owner_type varchar(100) NOT NULL,
                owner_id uuid NOT NULL,
                idempotency_key varchar(200) NOT NULL,
                event_type varchar(100) NOT NULL,
                schema_version integer NOT NULL,
                canonical_payload bytea NULL,
                payload_hash varchar(64) NOT NULL,
                payload_length integer NOT NULL,
                correlation_id varchar(200) NOT NULL,
                trace_parent varchar(55) NULL,
                status varchar(30) NOT NULL,
                attempt_count integer NOT NULL,
                claim_owner varchar(200) NULL,
                claimed_at timestamptz NULL,
                claim_expires_at timestamptz NULL,
                occurred_at timestamptz NOT NULL,
                created_at timestamptz NOT NULL,
                last_attempt_at timestamptz NULL,
                next_attempt_at timestamptz NULL,
                ambiguous_since_at timestamptz NULL,
                reconcile_until timestamptz NULL,
                provider_application_reference varchar(200) NULL,
                provider_message_reference varchar(200) NULL,
                failure_code varchar(100) NULL,
                published_at timestamptz NULL,
                dead_lettered_at timestamptz NULL,
                payload_purged_at timestamptz NULL,
                resolution_reason varchar(500) NULL,
                resolved_at timestamptz NULL,
                resolved_by_operator_account_id uuid NULL,
                CONSTRAINT ux_outbound_webhook_publications_owner_idempotency UNIQUE (owner_type, owner_id, idempotency_key),
                CONSTRAINT ck_outbound_webhook_publications_payload_integrity CHECK (
                    payload_length > 0 AND payload_length <= 65536
                    AND payload_hash ~ '^[0-9a-f]{64}$'
                    AND canonical_payload IS NOT NULL
                    AND payload_purged_at IS NULL
                    AND payload_length = octet_length(canonical_payload)
                    AND payload_hash = encode(sha256(canonical_payload), 'hex')),
                CONSTRAINT ck_outbound_webhook_publications_correlation CHECK (
                    correlation_id = btrim(correlation_id)
                    AND length(correlation_id) BETWEEN 1 AND 200),
                CONSTRAINT ck_outbound_webhook_publications_trace_parent CHECK (
                    trace_parent IS NULL
                    OR trace_parent ~ '^00-[0-9a-f]{32}-[0-9a-f]{16}-[0-9a-f]{2}$')
            );
            """);

    private static async Task<string> CreateDatabaseAsync(
        string administrativeConnection,
        string databaseName)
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
        await using var connection = new NpgsqlConnection(administrativeConnection);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE)";
        await command.ExecuteNonQueryAsync();
    }
}
