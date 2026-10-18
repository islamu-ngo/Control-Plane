// ABOUTME: Locks the API runtime advisory-lease shutdown contract to cancellation-aware release.
// ABOUTME: Prevents pooled lock sessions and preserves last-stop ordering behind durable workers.

namespace Event.ControlPlane.Architecture.Tests;

public sealed class RuntimeLeaseShutdownTests
{
    [Test]
    public async Task RuntimeLeaseReleaseIsBoundedNonPooledAndStoppedLast()
    {
        string root = FindRepositoryRoot();
        string lease = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src/Event.ControlPlane.Persistence/ControlPlaneExclusiveOperationLock.cs"));
        string service = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src/Event.ControlPlane.API/Platform/ControlPlaneRuntimeExclusivityService.cs"));
        string program = await File.ReadAllTextAsync(Path.Combine(
            root,
            "src/Event.ControlPlane.API/Program.cs"));

        await Assert.That(lease).Contains("Pooling = false");
        await Assert.That(lease).Contains("CommandTimeout = CommandTimeoutSeconds");
        await Assert.That(lease).Contains("CancellationTimeout = CancellationTimeoutMilliseconds");
        await Assert.That(lease).Contains("ExecuteScalarAsync(cancellationToken)");
        await Assert.That(lease).Contains("await connection.CloseAsync()");
        await Assert.That(lease).Contains("await connection.DisposeAsync()");
        await Assert.That(service).Contains("await lease.ReleaseAsync(cancellationToken)");

        int exclusivityRegistration = program.IndexOf(
            "AddHostedService<ControlPlaneRuntimeExclusivityService>()",
            StringComparison.Ordinal);
        int firstWorkerRegistration = program.IndexOf(
            "AddProvisioningOperationRunner",
            StringComparison.Ordinal);
        await Assert.That(exclusivityRegistration).IsGreaterThanOrEqualTo(0);
        await Assert.That(firstWorkerRegistration).IsGreaterThan(exclusivityRegistration);
    }

    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null
               && !File.Exists(Path.Combine(current.FullName, "Event.ControlPlane.slnx")))
        {
            current = current.Parent;
        }

        return current?.FullName
            ?? throw new InvalidOperationException(
                "Unable to locate the Event Control Plane repository root.");
    }
}
