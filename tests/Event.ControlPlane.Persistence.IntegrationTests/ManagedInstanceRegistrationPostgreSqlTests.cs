// ABOUTME: Exercises managed-instance registration races through independent PostgreSQL EF contexts.
// ABOUTME: Proves optimistic-concurrency losers reconcile receipts and revoke unused credential files.

using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Registration;
using Event.ControlPlane.Domain.Security;
using Event.ControlPlane.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Event.ControlPlane.Persistence.IntegrationTests;

public sealed class ManagedInstanceRegistrationPostgreSqlTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 19, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid PartnerId = Guid.Parse("01980c00-0000-7000-8000-000000000001");
    private static readonly Guid CustomerId = Guid.Parse("01980c00-0000-7000-8000-000000000002");
    private static readonly Guid InstanceId = Guid.Parse("01980c00-0000-7000-8000-000000000003");
    private static readonly Guid ChallengeId = Guid.Parse("01980c00-0000-7000-8000-000000000004");
    private static readonly Guid WinnerAttemptId = Guid.Parse("01980c00-0000-7000-8000-000000000005");
    private static readonly Guid LoserAttemptId = Guid.Parse("01980c00-0000-7000-8000-000000000006");
    private static readonly Guid EventInstanceId = Guid.Parse("01980c00-0000-7000-8000-000000000007");
    private const string RegistrationToken = "real-postgres-registration-token";

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RealPostgreSql_ConcurrentRegistrationReconcilesExactAndRejectsAlteredLoser(
        bool alterLosingRequest)
    {
        var administrativeConnection = Environment.GetEnvironmentVariable(
            "CONTROL_PLANE_POSTGRES_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(administrativeConnection))
        {
            Skip.Test("Set CONTROL_PLANE_POSTGRES_TEST_CONNECTION to run real PostgreSQL registration races.");
            return;
        }

        var databaseName = $"cp_registration_race_{Guid.CreateVersion7():N}";
        var connectionString = await CreateDatabaseAsync(administrativeConnection, databaseName);
        try
        {
            await SeedAsync(connectionString);
            await using var winnerContext = CreateContext(connectionString);
            await using var loserContext = CreateContext(connectionString);
            var gate = new RegistrationRaceGate();
            var credentials = new RecordingCredentialStore();
            var winnerHandler = CreateHandler(
                winnerContext,
                credentials,
                new BarrierChallengeRepository(
                    new RegistrationChallengeRepository(winnerContext),
                    gate,
                    waitForWinner: false),
                new SignalingUnitOfWork(
                    new ControlPlaneUnitOfWork(winnerContext),
                    gate));
            var loserHandler = CreateHandler(
                loserContext,
                credentials,
                new BarrierChallengeRepository(
                    new RegistrationChallengeRepository(loserContext),
                    gate,
                    waitForWinner: true),
                new ControlPlaneUnitOfWork(loserContext));
            var winnerCommand = RegistrationCommand(WinnerAttemptId);
            var loserCommand = alterLosingRequest
                ? RegistrationCommand(LoserAttemptId)
                : winnerCommand;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));

            var winnerTask = winnerHandler.Handle(winnerCommand, timeout.Token);
            var loserTask = loserHandler.Handle(loserCommand, timeout.Token);
            var winner = await winnerTask;
            var loser = await loserTask;

            await Assert.That(winner.IsSuccess).IsTrue();
            await Assert.That(winner.Value!.Replay).IsFalse();
            await Assert.That(loser.IsSuccess).IsEqualTo(!alterLosingRequest);
            if (alterLosingRequest)
            {
                await Assert.That(loser.Error!.Code).IsEqualTo("registration_challenge_invalid");
                await Assert.That(loser.Error.Category)
                    .IsEqualTo(ApplicationErrorCategory.Authentication);
            }
            else
            {
                await Assert.That(loser.Value!.Replay).IsTrue();
            }

            await Assert.That(credentials.Stored).Count().IsEqualTo(4);
            await Assert.That(credentials.Revoked).IsEmpty();

            await using var verification = CreateContext(connectionString);
            var persistedInstance = await verification.ManagedEventInstances.SingleAsync(timeout.Token);
            var persistedChallenge = await verification.RegistrationChallenges.SingleAsync(timeout.Token);
            await Assert.That(persistedInstance.MatchesRegistrationReceipt(
                winnerCommand.RegistrationAttemptId,
                winnerCommand.RequestHash)).IsTrue();
            await Assert.That(persistedChallenge.Status)
                .IsEqualTo(RegistrationChallengeStatus.Consumed);
            await Assert.That(persistedChallenge.AttemptCount).IsEqualTo(1);
            await Assert.That(await verification.MachineCredentialMetadata.CountAsync(timeout.Token))
                .IsEqualTo(2);
            var cleanupIntents = await verification.CredentialFileIntents
                .AsNoTracking()
                .ToArrayAsync(timeout.Token);
            await Assert.That(cleanupIntents).Count().IsEqualTo(2);
            await Assert.That(cleanupIntents.All(intent =>
                intent.Kind == CredentialFileKind.Machine
                && intent.Purpose == CredentialFileIntentPurpose.Delete)).IsTrue();
            await Assert.That(await verification.AuditEntries.CountAsync(timeout.Token)).IsEqualTo(1);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await DropDatabaseAsync(administrativeConnection, databaseName);
        }
    }

    private static CompleteManagedInstanceRegistrationCommandHandler CreateHandler(
        ControlPlaneDbContext context,
        IMachineCredentialStore credentialStore,
        IRegistrationChallengeRepository challenges,
        IUnitOfWork unitOfWork)
    {
        var clock = new FixedClock();
        var credentialIntents = new CredentialFileIntentCoordinator(
            new CredentialFileIntentRepository(context),
            unitOfWork,
            clock,
            NullLogger<CredentialFileIntentCoordinator>.Instance);
        return new(
            new ManagedEventInstanceRepository(context),
            challenges,
            new MachineCredentialMetadataRepository(context),
            credentialStore,
            credentialIntents,
            unitOfWork,
            new Version7UuidGenerator(),
            clock,
            new FixedRequestContext(),
            new AuditEntryRepository(context));
    }

    private static CompleteManagedInstanceRegistrationCommand RegistrationCommand(Guid attemptId)
    {
        var expiry = Now.UtcDateTime.AddDays(90);
        var eventToControlPlane = new ManagedInstanceCredentialInput(
            "event-to-control-plane",
            "event-to-control-plane-secret",
            [EventManagementContract.EventToControlPlaneScope],
            expiry);
        var controlPlaneToEvent = new ManagedInstanceCredentialInput(
            "control-plane-to-event",
            "control-plane-to-event-secret",
            [
                EventManagementContract.ControlPlaneReadScope,
                EventManagementContract.ControlPlaneWriteScope
            ],
            expiry);
        return new CompleteManagedInstanceRegistrationCommand(
            InstanceId,
            attemptId,
            EventInstanceId,
            RegistrationToken,
            RequestHash(attemptId, eventToControlPlane, controlPlaneToEvent),
            EventManagementContract.ApiVersion,
            "1.2.3",
            EventDeploymentMode.SingleTenant,
            eventToControlPlane,
            controlPlaneToEvent);
    }

    private static string RequestHash(
        Guid attemptId,
        ManagedInstanceCredentialInput eventToControlPlane,
        ManagedInstanceCredentialInput controlPlaneToEvent)
    {
        var canonical = string.Join(
            '\n',
            attemptId.ToString("D"),
            InstanceId.ToString("D"),
            EventInstanceId.ToString("D"),
            EventManagementContract.ApiVersion,
            "1.2.3",
            EventDeploymentMode.SingleTenant.ToString(),
            eventToControlPlane.KeyId,
            Fingerprint(eventToControlPlane.Secret),
            controlPlaneToEvent.KeyId,
            Fingerprint(controlPlaneToEvent.Secret),
            eventToControlPlane.ExpiresAt.ToString("O"),
            controlPlaneToEvent.ExpiresAt.ToString("O"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)))
            .ToLowerInvariant();
    }

    private static string Fingerprint(string secret) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    private static async Task SeedAsync(string connectionString)
    {
        await using var context = CreateContext(connectionString);
        await context.Database.MigrateAsync();
        var partner = PartnerAccount.Create(PartnerId, "ISLAMU", Now);
        var customer = CustomerAccount.Create(
            CustomerId,
            PartnerId,
            "ISLAMU",
            null,
            null,
            Now);
        var instance = ManagedEventInstance.CreateAdopted(
            InstanceId,
            CustomerId,
            "ISLAMU Event Production",
            EventDeploymentMode.SingleTenant,
            ManagedEventEnvironment.Production,
            new Uri("https://events.islamu.example"),
            Now);
        var challenge = RegistrationChallenge.CreateSha256(
            ChallengeId,
            null,
            InstanceId,
            SHA256.HashData(Encoding.UTF8.GetBytes(RegistrationToken)),
            RegistrationChallenge.MaximumAttempts,
            Now,
            Now.Add(RegistrationChallenge.MaximumLifetime));
        context.AddRange(partner, customer, instance, challenge);
        await context.SaveChangesAsync();
    }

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
        await using var command = connection.CreateCommand();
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
        await using var command = connection.CreateCommand();
        command.CommandText = $"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE)";
        await command.ExecuteNonQueryAsync();
    }

    private sealed class BarrierChallengeRepository(
        IRegistrationChallengeRepository inner,
        RegistrationRaceGate gate,
        bool waitForWinner) : IRegistrationChallengeRepository
    {
        public Task<RegistrationChallenge?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken) =>
            inner.GetByIdAsync(id, cancellationToken);

        public async Task<RegistrationChallenge?> ReloadAsync(
            Guid id,
            CancellationToken cancellationToken)
        {
            var challenge = await inner.ReloadAsync(id, cancellationToken);
            await gate.AfterReloadAsync(waitForWinner, cancellationToken);
            return challenge;
        }

        public Task<RegistrationChallenge?> GetActiveByInstanceIdAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken) =>
            inner.GetActiveByInstanceIdAsync(managedEventInstanceId, cancellationToken);

        public Task<RegistrationChallenge?> GetAuthenticatableByInstanceIdAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken) =>
            inner.GetAuthenticatableByInstanceIdAsync(managedEventInstanceId, cancellationToken);

        public Task<IReadOnlyList<RegistrationChallenge>> ListCleanupDueAsync(
            DateTimeOffset dueAt,
            int maximumCount,
            CancellationToken cancellationToken) =>
            inner.ListCleanupDueAsync(dueAt, maximumCount, cancellationToken);

        public Task AddAsync(
            RegistrationChallenge challenge,
            CancellationToken cancellationToken) =>
            inner.AddAsync(challenge, cancellationToken);
    }

    private sealed class RegistrationRaceGate
    {
        private readonly TaskCompletionSource _bothReloaded =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _winnerCommitted =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _reloads;

        public async Task AfterReloadAsync(bool waitForWinner, CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _reloads) == 2)
            {
                _bothReloaded.TrySetResult();
            }

            await _bothReloaded.Task.WaitAsync(cancellationToken);
            if (waitForWinner)
            {
                await _winnerCommitted.Task.WaitAsync(cancellationToken);
            }
        }

        public void WinnerCompleted(Exception? failure)
        {
            if (failure is null)
            {
                _winnerCommitted.TrySetResult();
            }
            else
            {
                _winnerCommitted.TrySetException(failure);
            }
        }
    }

    private sealed class SignalingUnitOfWork(
        IUnitOfWork inner,
        RegistrationRaceGate gate) : IUnitOfWork
    {
        public async Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken) =>
            await inner.ExecuteInTransactionAsync(operation, cancellationToken);

        public async Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken)
        {
            Exception? failure = null;
            try
            {
                return await inner.ExecuteInTransactionAsync(operation, cancellationToken);
            }
            catch (Exception exception)
            {
                failure = exception;
                throw;
            }
            finally
            {
                gate.WinnerCompleted(failure);
            }
        }
    }

    private sealed class RecordingCredentialStore : IMachineCredentialStore
    {
        private readonly object _gate = new();
        public List<MachineCredentialReference> Stored { get; } = [];
        public List<MachineCredentialReference> Revoked { get; } = [];

        public MachineCredentialReference ReserveReference() =>
            new($"machine:{Guid.CreateVersion7():N}");

        public Task StoreAsync(
            MachineCredentialReference reference,
            ReadOnlyMemory<char> credential,
            CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                Stored.Add(reference);
            }

            return Task.CompletedTask;
        }

        public Task<MachineCredentialReference> StoreAsync(
            ReadOnlyMemory<char> credential,
            CancellationToken cancellationToken)
        {
            var reference = new MachineCredentialReference($"machine:{Guid.CreateVersion7():N}");
            lock (_gate)
            {
                Stored.Add(reference);
            }

            return Task.FromResult(reference);
        }

        public Task<TResult> UseAsync<TResult>(
            MachineCredentialReference reference,
            UseCredentialAsync<TResult> useCredential,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<MachineCredentialReference> RotateAsync(
            MachineCredentialReference reference,
            ReadOnlyMemory<char> replacement,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task RevokeAsync(
            MachineCredentialReference reference,
            CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                Revoked.Add(reference);
            }

            return Task.CompletedTask;
        }
    }

    private sealed class Version7UuidGenerator : IUuidGenerator
    {
        public Guid New() => Guid.CreateVersion7();
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => Now.AddMinutes(1);
    }

    private sealed class FixedRequestContext : IRequestContext
    {
        public string CorrelationId => "registration-race";
    }
}
