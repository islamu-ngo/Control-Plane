// ABOUTME: Runs bounded protected-credential cleanup batches with one fresh persistence scope.
// ABOUTME: Reports secret-free heartbeat state and relies on durable lease fencing across replicas.

using Event.ControlPlane.API.Health;
using Event.ControlPlane.Application.Security;
using Microsoft.Extensions.Options;

namespace Event.ControlPlane.API.Security;

public sealed class CredentialFileIntentWorkerOptions
{
    public const string SectionName = "CredentialFileIntentWorker";

    public bool Enabled { get; set; } = true;
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(5);
    public int BatchSize { get; set; } = 20;
}

public static class CredentialFileIntentWorkerRegistration
{
    public static IServiceCollection AddCredentialFileIntentWorker(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<CredentialFileIntentWorkerOptions>()
            .Bind(configuration.GetSection(CredentialFileIntentWorkerOptions.SectionName))
            .Validate(
                value => value.PollInterval >= TimeSpan.FromMilliseconds(250)
                    && value.PollInterval <= TimeSpan.FromMinutes(1),
                "CredentialFileIntentWorker:PollInterval must be between 250 milliseconds and one minute.")
            .Validate(
                value => value.BatchSize is >= 1 and <= 100,
                "CredentialFileIntentWorker:BatchSize must be between one and one hundred.")
            .ValidateOnStart();
        services.AddHostedService<CredentialFileIntentHostedService>();
        return services;
    }
}

internal sealed class CredentialFileIntentHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<CredentialFileIntentWorkerOptions> options,
    ControlPlaneWorkerState workerState,
    ControlPlaneWorkerReadinessGate readinessGate,
    ILogger<CredentialFileIntentHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        workerState.Report(
            ControlPlaneWorkerState.CredentialFileCleanup,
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
                        ControlPlaneWorkerState.CredentialFileCleanup,
                        stoppingToken))
                {
                    workerState.Report(
                        ControlPlaneWorkerState.CredentialFileCleanup,
                        enabled: true,
                        settings.PollInterval,
                        succeeded: true);
                    await Task.Delay(settings.PollInterval, stoppingToken);
                    continue;
                }

                await using var scope = scopeFactory.CreateAsyncScope();
                workerState.Report(
                    ControlPlaneWorkerState.CredentialFileCleanup,
                    enabled: true,
                    settings.PollInterval,
                    succeeded: true,
                    inFlight: true);
                processed = await scope.ServiceProvider
                    .GetRequiredService<CredentialFileIntentProcessor>()
                    .ProcessDueAsync(claimOwner, settings.BatchSize, stoppingToken);
                workerState.Report(
                    ControlPlaneWorkerState.CredentialFileCleanup,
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
                    ControlPlaneWorkerState.CredentialFileCleanup,
                    enabled: true,
                    settings.PollInterval,
                    succeeded: false);
                logger.LogError(
                    "Credential file cleanup worker iteration failed with {ExceptionType}.",
                    exception.GetType().Name);
            }

            if (processed == 0)
            {
                await Task.Delay(settings.PollInterval, stoppingToken);
            }
        }
    }
}
