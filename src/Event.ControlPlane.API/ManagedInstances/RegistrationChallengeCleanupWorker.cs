// ABOUTME: Hosts bounded registration bootstrap cleanup batches with a fresh persistence scope.
// ABOUTME: Relies on idempotent challenge-ID revocation and optimistic challenge transitions across replicas.

using Event.ControlPlane.Application.Features.ManagedInstances;
using Microsoft.Extensions.Options;

namespace Event.ControlPlane.API.ManagedInstances;

public sealed class RegistrationChallengeCleanupWorkerOptions
{
    public const string SectionName = "RegistrationChallengeCleanupWorker";

    public bool Enabled { get; set; } = true;
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(5);
    public int BatchSize { get; set; } = 20;
}

public static class RegistrationChallengeCleanupWorkerRegistration
{
    public static IServiceCollection AddRegistrationChallengeCleanupWorker(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<RegistrationChallengeCleanupWorkerOptions>()
            .Bind(configuration.GetSection(RegistrationChallengeCleanupWorkerOptions.SectionName))
            .Validate(
                value => value.PollInterval >= TimeSpan.FromMilliseconds(250)
                    && value.PollInterval <= TimeSpan.FromMinutes(1),
                "RegistrationChallengeCleanupWorker:PollInterval must be between 250 milliseconds and one minute.")
            .Validate(
                value => value.BatchSize is >= 1 and <= 100,
                "RegistrationChallengeCleanupWorker:BatchSize must be between one and one hundred.")
            .ValidateOnStart();
        services.AddHostedService<RegistrationChallengeCleanupHostedService>();
        return services;
    }
}

internal sealed class RegistrationChallengeCleanupHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<RegistrationChallengeCleanupWorkerOptions> options,
    Health.ControlPlaneWorkerState workerState,
    Health.ControlPlaneWorkerReadinessGate readinessGate,
    ILogger<RegistrationChallengeCleanupHostedService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        workerState.Report(
            Health.ControlPlaneWorkerState.RegistrationCleanup,
            settings.Enabled,
            settings.PollInterval,
            succeeded: true);
        if (!settings.Enabled)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var processed = 0;
            try
            {
                if (!await readinessGate.CanClaimAsync(
                        Health.ControlPlaneWorkerState.RegistrationCleanup,
                        stoppingToken))
                {
                    workerState.Report(
                        Health.ControlPlaneWorkerState.RegistrationCleanup,
                        enabled: true,
                        settings.PollInterval,
                        succeeded: true);
                    await Task.Delay(settings.PollInterval, stoppingToken);
                    continue;
                }

                await using var scope = scopeFactory.CreateAsyncScope();
                var processor = scope.ServiceProvider
                    .GetRequiredService<RegistrationChallengeCleanupProcessor>();
                workerState.Report(
                    Health.ControlPlaneWorkerState.RegistrationCleanup,
                    enabled: true,
                    settings.PollInterval,
                    succeeded: true,
                    inFlight: true);
                processed = await processor.ProcessDueAsync(settings.BatchSize, stoppingToken);
                workerState.Report(
                    Health.ControlPlaneWorkerState.RegistrationCleanup,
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
                    Health.ControlPlaneWorkerState.RegistrationCleanup,
                    enabled: true,
                    settings.PollInterval,
                    succeeded: false,
                    inFlight: false);
                logger.LogError(
                    "Registration challenge cleanup worker iteration failed with {ExceptionType}.",
                    exception.GetType().Name);
            }

            if (processed == 0)
            {
                await Task.Delay(settings.PollInterval, stoppingToken);
            }
        }
    }
}
