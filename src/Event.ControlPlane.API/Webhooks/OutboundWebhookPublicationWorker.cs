// ABOUTME: Hosts durable Svix publication processing with a fresh dependency scope for every bounded batch.
// ABOUTME: Reports worker health while allowing provider outages to degrade publication without blocking core state.

using Event.ControlPlane.Application.Webhooks;
using Event.ControlPlane.API.Health;
using Microsoft.Extensions.Options;

namespace Event.ControlPlane.API.Webhooks;

public sealed class OutboundWebhookPublicationWorkerOptions
{
    public const string SectionName = "OutboundWebhookPublicationWorker";
    public bool Enabled { get; set; } = true;
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(5);
    public int BatchSize { get; set; } = 20;
}

public static class OutboundWebhookPublicationWorkerRegistration
{
    public static IServiceCollection AddOutboundWebhookPublicationWorker(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<OutboundWebhookPublicationWorkerOptions>()
            .Bind(configuration.GetSection(OutboundWebhookPublicationWorkerOptions.SectionName))
            .Validate(
                value => value.PollInterval >= TimeSpan.FromMilliseconds(250)
                    && value.PollInterval <= TimeSpan.FromMinutes(1),
                "OutboundWebhookPublicationWorker:PollInterval must be between 250 milliseconds and one minute.")
            .Validate(
                value => value.BatchSize is >= 1 and <= 100,
                "OutboundWebhookPublicationWorker:BatchSize must be between one and one hundred.")
            .ValidateOnStart();
        services.AddHostedService<OutboundWebhookPublicationHostedService>();
        return services;
    }
}

internal sealed class OutboundWebhookPublicationHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<OutboundWebhookPublicationWorkerOptions> options,
    ControlPlaneWorkerState workerState,
    Health.ControlPlaneWorkerReadinessGate readinessGate,
    ILogger<OutboundWebhookPublicationHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        workerState.Report(
            ControlPlaneWorkerState.WebhookPublications,
            settings.Enabled,
            settings.PollInterval,
            succeeded: true);
        if (!settings.Enabled)
        {
            return;
        }

        var claimOwner = $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid():N}";
        while (!stoppingToken.IsCancellationRequested)
        {
            var processed = 0;
            try
            {
                if (!await readinessGate.CanClaimAsync(
                        ControlPlaneWorkerState.WebhookPublications,
                        stoppingToken))
                {
                    workerState.Report(
                        ControlPlaneWorkerState.WebhookPublications,
                        enabled: true,
                        settings.PollInterval,
                        succeeded: true);
                    await Task.Delay(settings.PollInterval, stoppingToken);
                    continue;
                }

                await using var scope = scopeFactory.CreateAsyncScope();
                workerState.Report(
                    ControlPlaneWorkerState.WebhookPublications,
                    enabled: true,
                    settings.PollInterval,
                    succeeded: true,
                    inFlight: true);
                var processor = scope.ServiceProvider
                    .GetRequiredService<OutboundWebhookPublicationProcessor>();
                processed = await processor.ProcessDueAsync(
                    claimOwner,
                    settings.BatchSize,
                    stoppingToken);
                processed += await processor.PurgeTerminalPayloadsAsync(
                    settings.BatchSize,
                    stoppingToken);
                workerState.Report(
                    ControlPlaneWorkerState.WebhookPublications,
                    enabled: true,
                    settings.PollInterval,
                    succeeded: true);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                workerState.Report(
                    ControlPlaneWorkerState.WebhookPublications,
                    enabled: true,
                    settings.PollInterval,
                    succeeded: false);
                logger.LogError(
                    "Webhook publication worker iteration failed with {ExceptionType}.",
                    exception.GetType().Name);
            }

            if (processed == 0)
            {
                await Task.Delay(settings.PollInterval, stoppingToken);
            }
        }
    }
}
