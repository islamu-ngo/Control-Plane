// ABOUTME: Runs Control Plane database migrations as a one-shot hosted job.
// ABOUTME: Uses a PostgreSQL advisory lock so only one migrator applies schema changes.

using Event.ControlPlane.Persistence;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Webhooks;
using Event.ControlPlane.Application.Webhooks;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.MigrationService;

internal sealed class DatabaseMigrationWorker(
    IServiceScopeFactory scopeFactory,
    MigrationState state,
    IConfiguration configuration,
    ISvixMessagePublisher svix,
    IHostApplicationLifetime lifetime,
    ILogger<DatabaseMigrationWorker> logger) : BackgroundService
{
    private const long AdvisoryLockKey = 0x43504D4947524154;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        state.MarkRunning();
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
            await WaitForDatabaseAsync(dbContext, stoppingToken);
            await ApplyMigrationsAsync(dbContext, stoppingToken);
            await ReconcileSvixApplicationAsync(dbContext, stoppingToken);
            state.MarkSucceeded();
            logger.LogInformation("Control Plane database migrations completed.");
        }
        catch (OperationCanceledException exception)
        {
            state.MarkFailed();
            Environment.ExitCode = 1;
            logger.LogCritical(exception, "Control Plane database migration was interrupted before completion.");
        }
        catch (Exception exception)
        {
            state.MarkFailed();
            Environment.ExitCode = 1;
            logger.LogCritical(exception, "Control Plane database migration failed.");
        }
        finally
        {
            lifetime.StopApplication();
        }
    }

    private async Task WaitForDatabaseAsync(ControlPlaneDbContext dbContext, CancellationToken cancellationToken)
    {
        var timeout = TimeSpan.FromSeconds(configuration.GetValue("Migration:DatabaseReadyTimeoutSeconds", 120));
        var retryDelay = TimeSpan.FromSeconds(configuration.GetValue("Migration:DatabaseReadyRetrySeconds", 2));
        var deadline = DateTimeOffset.UtcNow.Add(timeout);

        while (DateTimeOffset.UtcNow <= deadline)
        {
            if (await dbContext.Database.CanConnectAsync(cancellationToken))
            {
                return;
            }

            await Task.Delay(retryDelay, cancellationToken);
        }

        throw new TimeoutException("PostgreSQL did not become ready before the migration timeout.");
    }

    private async Task ApplyMigrationsAsync(
        ControlPlaneDbContext dbContext,
        CancellationToken cancellationToken)
    {
        await dbContext.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await dbContext.Database.ExecuteSqlRawAsync(
                $"SELECT pg_advisory_lock({AdvisoryLockKey})",
                cancellationToken);
            try
            {
                await dbContext.Database.MigrateAsync(cancellationToken);
                await ReconcilePartnerBootstrapAsync(dbContext, cancellationToken);
            }
            finally
            {
                await dbContext.Database.ExecuteSqlRawAsync(
                    $"SELECT pg_advisory_unlock({AdvisoryLockKey})",
                    cancellationToken);
            }
        }
        finally
        {
            await dbContext.Database.CloseConnectionAsync();
        }
    }

    private async Task ReconcilePartnerBootstrapAsync(
        ControlPlaneDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var configuredId = configuration["PartnerBootstrap:PartnerAccountId"];
        var displayName = configuration["PartnerBootstrap:DisplayName"];
        if (configuredId is null && displayName is null)
        {
            return;
        }

        if (!Guid.TryParse(configuredId, out var partnerAccountId)
            || partnerAccountId.Version != 7
            || string.IsNullOrWhiteSpace(displayName))
        {
            throw new InvalidOperationException(
                "Partner bootstrap requires a UUIDv7 account ID and display name.");
        }

        displayName = displayName.Trim();
        var now = DateTimeOffset.UtcNow;

        var activePartner = await dbContext.PartnerAccounts.SingleOrDefaultAsync(
            partner => partner.Status == AccountStatus.Active,
            cancellationToken);
        if (activePartner is not null)
        {
            if (activePartner.Id != partnerAccountId)
            {
                throw new InvalidOperationException(
                    "The active partner does not match the Keycloak machine binding.");
            }

            if (!activePartner.DisplayName.Equals(displayName, StringComparison.Ordinal))
            {
                activePartner.Rename(displayName, now);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            return;
        }

        var configuredPartner = await dbContext.PartnerAccounts.SingleOrDefaultAsync(
            partner => partner.Id == partnerAccountId,
            cancellationToken);
        if (configuredPartner is not null)
        {
            configuredPartner.Rename(displayName, now);
            configuredPartner.SetStatus(AccountStatus.Active, now);
            await dbContext.SaveChangesAsync(cancellationToken);
            return;
        }

        await dbContext.PartnerAccounts.AddAsync(
            PartnerAccount.Create(
                partnerAccountId,
                displayName,
                now),
            cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task ReconcileSvixApplicationAsync(
        ControlPlaneDbContext dbContext,
        CancellationToken cancellationToken)
    {
        string? configuredId = configuration["PartnerBootstrap:PartnerAccountId"];
        if (!Guid.TryParse(configuredId, out Guid partnerAccountId) || partnerAccountId.Version != 7)
        {
            return;
        }

        SvixApplicationResult result = await svix.EnsureApplicationAsync(
            new SvixEnsureApplicationRequest(
                partnerAccountId,
                $"partner-{partnerAccountId:N}",
                $"Partner {partnerAccountId:D}",
                partnerAccountId.ToString("D")),
            cancellationToken);
        if (result.Outcome != SvixApplicationOutcome.Ready
            || string.IsNullOrWhiteSpace(result.ApplicationReference))
        {
            throw new InvalidOperationException("Svix application provisioning did not converge.");
        }

        PartnerWebhookApplication? existing = await dbContext.PartnerWebhookApplications
            .SingleOrDefaultAsync(mapping => mapping.PartnerAccountId == partnerAccountId, cancellationToken);
        if (existing is not null)
        {
            if (!existing.ProviderApplicationReference.Equals(
                    result.ApplicationReference,
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Svix application mapping does not match the provider.");
            }

            return;
        }

        await dbContext.PartnerWebhookApplications.AddAsync(
            PartnerWebhookApplication.Create(
                Guid.CreateVersion7(),
                partnerAccountId,
                result.ApplicationReference,
                DateTimeOffset.UtcNow),
            cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
