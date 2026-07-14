// ABOUTME: Hosts callback outbox dispatch inside the private API with a fresh scope per bounded batch.
// ABOUTME: Uses durable owner leases so shutdowns and crashes recover without losing callback deliveries.

using Event.ControlPlane.Application.Features.Onboarding;
using Microsoft.Extensions.Options;

namespace Event.ControlPlane.API.Onboarding;

public sealed class CallbackDeliveryWorkerOptions
{
    public const string SectionName = "CallbackDeliveryWorker";

    public bool Enabled { get; set; } = true;
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(5);
    public int BatchSize { get; set; } = 20;
}

public static class ClientOnboardingCallbackWorkerRegistration
{
    public static IServiceCollection AddClientOnboardingCallbackWorker(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<CallbackDeliveryWorkerOptions>()
            .Bind(configuration.GetSection(CallbackDeliveryWorkerOptions.SectionName))
            .Validate(
                value => value.PollInterval >= TimeSpan.FromMilliseconds(250)
                    && value.PollInterval <= TimeSpan.FromMinutes(1),
                "CallbackDeliveryWorker:PollInterval must be between 250 milliseconds and one minute.")
            .Validate(
                value => value.BatchSize is >= 1 and <= 100,
                "CallbackDeliveryWorker:BatchSize must be between one and one hundred.")
            .ValidateOnStart();
        services.AddHostedService<ClientOnboardingCallbackHostedService>();
        return services;
    }
}

internal sealed class ClientOnboardingCallbackHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<CallbackDeliveryWorkerOptions> options,
    Health.ControlPlaneWorkerState workerState,
    Health.ControlPlaneWorkerReadinessGate readinessGate,
    ILogger<ClientOnboardingCallbackHostedService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        workerState.Report(
            Health.ControlPlaneWorkerState.Callbacks,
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
                        Health.ControlPlaneWorkerState.Callbacks,
                        stoppingToken))
                {
                    workerState.Report(
                        Health.ControlPlaneWorkerState.Callbacks,
                        enabled: true,
                        settings.PollInterval,
                        succeeded: true);
                    await Task.Delay(settings.PollInterval, stoppingToken);
                    continue;
                }

                await using var scope = scopeFactory.CreateAsyncScope();
                var processor = scope.ServiceProvider
                    .GetRequiredService<ClientOnboardingCallbackDeliveryProcessor>();
                workerState.Report(
                    Health.ControlPlaneWorkerState.Callbacks,
                    enabled: true,
                    settings.PollInterval,
                    succeeded: true,
                    inFlight: true);
                processed = await processor.ProcessDueAsync(
                    claimOwner,
                    settings.BatchSize,
                    stoppingToken);
                workerState.Report(
                    Health.ControlPlaneWorkerState.Callbacks,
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
                    Health.ControlPlaneWorkerState.Callbacks,
                    enabled: true,
                    settings.PollInterval,
                    succeeded: false,
                    inFlight: false);
                logger.LogError(exception, "Callback delivery worker iteration failed.");
            }

            if (processed == 0)
            {
                await Task.Delay(settings.PollInterval, stoppingToken);
            }
        }
    }
}
