// ABOUTME: Runs the explicit offline last-Owner recovery command with exclusive database access.
// ABOUTME: Derives the maintenance actor locally and emits only bounded secret-free results.

using Event.ControlPlane.Application;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Features.Operators;
using Event.ControlPlane.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

return await MaintenanceProgram.RunAsync(args);

internal static class MaintenanceProgram
{
    public static async Task<int> RunAsync(string[] args)
    {
        if (!TryParse(args, out var operatorAccountId, out var expectedRevision))
        {
            Console.Error.WriteLine(
                "Usage: Event.ControlPlane.Maintenance recover-last-owner --operator-id <uuidv7> --expected-revision <positive-integer>");
            return 2;
        }

        try
        {
            var builder = Host.CreateApplicationBuilder();
            builder.Services.AddControlPlaneApplication();
            builder.Services.AddControlPlanePersistence(builder.Configuration);
            builder.Services.AddSingleton<IClock, SystemClock>();
            builder.Services.AddSingleton<IUuidGenerator, Version7UuidGenerator>();
            using var host = builder.Build();
            var operationLock = host.Services.GetRequiredService<ControlPlaneExclusiveOperationLock>();
            await using var lease = await operationLock.TryAcquireRecoveryLeaseAsync(CancellationToken.None);
            if (lease is null)
            {
                Console.Error.WriteLine("Recovery refused: a Control Plane API process is running.");
                return 3;
            }

            await using var scope = host.Services.CreateAsyncScope();
            var service = scope.ServiceProvider.GetRequiredService<LastOwnerRecoveryService>();
            var actor = $"{Environment.UserName}@{Environment.MachineName}";
            var correlationId = Guid.CreateVersion7().ToString("N");
            var result = await service.RecoverAsync(
                new RecoverLastOwnerRequest(
                    operatorAccountId,
                    expectedRevision,
                    actor,
                    correlationId),
                CancellationToken.None);
            Console.WriteLine(
                $"Recovery result: {result.Status}; operator={operatorAccountId:D}; revision={result.ResultingRevision?.ToString() ?? "unchanged"}; correlation={correlationId}");
            return result.Status == LastOwnerRecoveryStatus.Recovered ? 0 : 4;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Recovery failed: {exception.GetType().Name}.");
            return 1;
        }
    }

    private static bool TryParse(string[] args, out Guid operatorAccountId, out long expectedRevision)
    {
        operatorAccountId = default;
        expectedRevision = default;
        return args.Length == 5
            && args[0].Equals("recover-last-owner", StringComparison.Ordinal)
            && args[1].Equals("--operator-id", StringComparison.Ordinal)
            && Guid.TryParse(args[2], out operatorAccountId)
            && operatorAccountId.Version == 7
            && args[3].Equals("--expected-revision", StringComparison.Ordinal)
            && long.TryParse(
                args[4],
                System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,
                out expectedRevision)
            && expectedRevision > 0;
    }

    private sealed class SystemClock : IClock
    {
        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    }

    private sealed class Version7UuidGenerator : IUuidGenerator
    {
        public Guid New() => Guid.CreateVersion7();
    }
}
