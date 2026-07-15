// ABOUTME: Hosts the durable provisioning processor inside the API with one fresh scope per claimed step.
// ABOUTME: Uses bounded polling, leases, backoff settings, and graceful cancellation without logging provider bodies.

using Event.ControlPlane.Application.Features.Operations;
using Microsoft.Extensions.Options;

namespace Event.ControlPlane.API.Operations;

public sealed class OperationRunnerOptions
{
    public const string SectionName = "OperationRunner";

    public bool Enabled { get; set; } = true;
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(2);
    public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromMinutes(2);
    public TimeSpan InitialRetryDelay { get; set; } = TimeSpan.FromSeconds(5);
    public TimeSpan MaximumRetryDelay { get; set; } = TimeSpan.FromMinutes(5);
    public TimeSpan DrainTimeout { get; set; } = TimeSpan.FromSeconds(115);
}

public static class ProvisioningOperationRunnerRegistration
{
    public static IServiceCollection AddProvisioningOperationRunner(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<OperationRunnerOptions>()
            .Bind(configuration.GetSection(OperationRunnerOptions.SectionName))
            .Validate(
                value => value.PollInterval is { } poll
                    && poll >= TimeSpan.FromMilliseconds(250)
                    && poll <= TimeSpan.FromMinutes(1),
                "OperationRunner:PollInterval must be between 250 milliseconds and one minute.")
            .Validate(
                value => value.LeaseDuration >= TimeSpan.FromSeconds(30)
                    && value.LeaseDuration <= Domain.Operations.ProvisioningOperation.MaximumLeaseDuration,
                "OperationRunner:LeaseDuration must be between thirty seconds and fifteen minutes.")
            .Validate(
                value => value.InitialRetryDelay >= TimeSpan.FromSeconds(1)
                    && value.MaximumRetryDelay >= value.InitialRetryDelay
                    && value.MaximumRetryDelay <= TimeSpan.FromHours(1),
                "OperationRunner retry delays are invalid.")
            .Validate(
                value => value.DrainTimeout >= TimeSpan.FromSeconds(30)
                    && value.DrainTimeout <= TimeSpan.FromSeconds(115),
                "OperationRunner:DrainTimeout must be between thirty and 115 seconds.")
            .ValidateOnStart();
        services.AddHostedService<ProvisioningOperationHostedService>();
        return services;
    }
}

internal sealed class ProvisioningOperationHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<OperationRunnerOptions> options,
    Health.ControlPlaneWorkerState workerState,
    Health.ControlPlaneWorkerReadinessGate readinessGate,
    ILogger<ProvisioningOperationHostedService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        workerState.Report(
            Health.ControlPlaneWorkerState.Operations,
            settings.Enabled,
            settings.PollInterval,
            succeeded: true);
        if (!settings.Enabled)
        {
            return;
        }

        var leaseOwner = $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid():N}";
        var execution = new ProvisioningExecutionSettings(
            settings.LeaseDuration,
            settings.InitialRetryDelay,
            settings.MaximumRetryDelay);
        using var drainCancellation = new CancellationTokenSource();
        using var stoppingRegistration = stoppingToken.Register(
            () => drainCancellation.CancelAfter(settings.DrainTimeout));
        while (!stoppingToken.IsCancellationRequested)
        {
            var processed = false;
            try
            {
                if (!await readinessGate.CanClaimAsync(
                        Health.ControlPlaneWorkerState.Operations,
                        stoppingToken))
                {
                    workerState.Report(
                        Health.ControlPlaneWorkerState.Operations,
                        enabled: true,
                        settings.PollInterval,
                        succeeded: true);
                    await Task.Delay(settings.PollInterval, stoppingToken);
                    continue;
                }

                await using var scope = scopeFactory.CreateAsyncScope();
                var processor = scope.ServiceProvider.GetRequiredService<ProvisioningOperationProcessor>();
                workerState.Report(
                    Health.ControlPlaneWorkerState.Operations,
                    enabled: true,
                    settings.PollInterval,
                    succeeded: true,
                    inFlight: true);
                processed = await processor.TryProcessNextAsync(
                    leaseOwner,
                    execution,
                    stoppingToken,
                    drainCancellation.Token);
                workerState.Report(
                    Health.ControlPlaneWorkerState.Operations,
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
                    Health.ControlPlaneWorkerState.Operations,
                    enabled: true,
                    settings.PollInterval,
                    succeeded: false,
                    inFlight: false);
                logger.LogError(
                    "Provisioning runner iteration failed with {ExceptionType}.",
                    exception.GetType().Name);
            }

            if (!processed)
            {
                await Task.Delay(settings.PollInterval, stoppingToken);
            }
        }
    }
}
