// ABOUTME: Drives deterministic seed, interruption, inspection, and restart phases for Todo 7 cleanup.
// ABOUTME: Emits only bounded counts while disposable files and database state stay outside the repository.

using System.Reflection;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Security;
using Event.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

const string Reference = "deployment-bootstrap:019920f23d4070008000000000000005";
const string FileCanary = "todo7-synthetic-file-canary";
var now = new DateTimeOffset(2026, 7, 19, 2, 0, 0, TimeSpan.Zero);

if (args.Length != 3 || args[0] is not ("seed" or "worker" or "inspect" or "restart"))
{
    throw new ArgumentException("Usage: MODE CONNECTION_STRING RUNTIME_DIRECTORY");
}

var mode = args[0];
var connectionString = args[1];
var runtimeDirectory = Path.GetFullPath(args[2]);
Directory.CreateDirectory(runtimeDirectory);

await using var provider = BuildProvider(connectionString);
await using var scope = provider.CreateAsyncScope();
var services = scope.ServiceProvider;
var dbContext = services.GetRequiredService<ControlPlaneDbContext>();

switch (mode)
{
    case "seed":
        await dbContext.Database.MigrateAsync();
        await File.WriteAllTextAsync(CredentialPath(runtimeDirectory), FileCanary);
        dbContext.CredentialFileIntents.Add(CredentialFileIntent.CreateDelete(
            CredentialFileKind.DeploymentBootstrap,
            Reference,
            now));
        await dbContext.SaveChangesAsync();
        Console.WriteLine("seeded=1;partners=0;remaining=1;files=1");
        break;
    case "worker":
        var gatePath = Path.Combine(runtimeDirectory, "deleted.gate");
        var blockingStore = new HarnessDeploymentStore(runtimeDirectory, gatePath);
        await CreateProcessor(services, blockingStore, now).ProcessDueAsync(
            "process-interruption-worker",
            1,
            CancellationToken.None);
        throw new InvalidOperationException("The interruption gate returned unexpectedly.");
    case "inspect":
        Console.WriteLine(
            $"partners={await dbContext.PartnerAccounts.CountAsync()};" +
            $"remaining={await dbContext.CredentialFileIntents.CountAsync()};" +
            $"files={Convert.ToInt32(File.Exists(CredentialPath(runtimeDirectory)))}");
        break;
    case "restart":
        var restartStore = new HarnessDeploymentStore(runtimeDirectory, gatePath: null);
        var processed = await CreateProcessor(
            services,
            restartStore,
            now.Add(CredentialFileIntentProcessor.ClaimLease).AddSeconds(1)).ProcessDueAsync(
                "process-restart-worker",
                1,
                CancellationToken.None);
        var audit = await dbContext.AuditEntries.AsNoTracking().SingleAsync();
        var auditText = string.Join('|',
            audit.ResourceId,
            audit.CorrelationId,
            string.Join('|', audit.Metadata.Select(pair => $"{pair.Key}={pair.Value}")));
        var auditPrivate = !auditText.Contains(Reference, StringComparison.Ordinal)
            && !auditText.Contains(Reference["deployment-bootstrap:".Length..], StringComparison.Ordinal)
            && !auditText.Contains(FileCanary, StringComparison.Ordinal)
            && !auditText.Contains(runtimeDirectory, StringComparison.Ordinal);
        Console.WriteLine(
            $"processed={processed};" +
            $"partners={await dbContext.PartnerAccounts.CountAsync()};" +
            $"remaining={await dbContext.CredentialFileIntents.CountAsync()};" +
            $"files={Convert.ToInt32(File.Exists(CredentialPath(runtimeDirectory)))};" +
            $"audit_partner_null={Convert.ToInt32(audit.PartnerAccountId is null)};" +
            $"audit_private={Convert.ToInt32(auditPrivate)}");
        break;
}

static ServiceProvider BuildProvider(string connectionString)
{
    var configuration = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:ControlPlaneDb"] = connectionString
        })
        .Build();
    var services = new ServiceCollection();
    services.AddLogging();
    services.AddControlPlanePersistence(configuration);
    return services.BuildServiceProvider();
}

static CredentialFileIntentProcessor CreateProcessor(
    IServiceProvider services,
    IDeploymentBootstrapSecretStore deploymentStore,
    DateTimeOffset now) =>
    new(
        services.GetRequiredService<ICredentialFileIntentRepository>(),
        Unsupported<IConnectorCredentialStore>(),
        Unsupported<IMachineCredentialStore>(),
        deploymentStore,
        services.GetRequiredService<IUnitOfWork>(),
        services.GetRequiredService<IAuditWriter>(),
        new Version7UuidGenerator(),
        new FixedClock(now));

static string CredentialPath(string runtimeDirectory) =>
    Path.Combine(
        runtimeDirectory,
        $"deployment-bootstrap-{Reference["deployment-bootstrap:".Length..]}.credential");

static T Unsupported<T>() where T : class => DispatchProxy.Create<T, UnsupportedProxy>();

internal sealed class FixedClock(DateTimeOffset utcNow) : IClock
{
    public DateTimeOffset UtcNow { get; } = utcNow;
}

internal sealed class Version7UuidGenerator : IUuidGenerator
{
    public Guid New() => Guid.CreateVersion7();
}

internal class UnsupportedProxy : DispatchProxy
{
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        throw new NotSupportedException(targetMethod?.Name);
}

internal sealed class HarnessDeploymentStore(string runtimeDirectory, string? gatePath)
    : IDeploymentBootstrapSecretStore
{
    private const string ReferencePrefix = "deployment-bootstrap:";

    public async Task RevokeAsync(
        DeploymentBootstrapCredentialReference reference,
        CancellationToken cancellationToken)
    {
        File.Delete(Path.Combine(
            runtimeDirectory,
            $"deployment-bootstrap-{reference.Value[ReferencePrefix.Length..]}.credential"));
        if (gatePath is null)
        {
            return;
        }

        await File.WriteAllTextAsync(gatePath, "deleted", cancellationToken);
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
    }

    public Task<TResult> UseAsync<TResult>(
        UseCredentialAsync<TResult> useSecret,
        CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task RotateAsync(
        ReadOnlyMemory<char> replacement,
        CancellationToken cancellationToken) => throw new NotSupportedException();
}
