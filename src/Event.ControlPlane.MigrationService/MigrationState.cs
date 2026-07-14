// ABOUTME: Tracks the one-shot migration job state for health checks.
// ABOUTME: Exposes only coarse status so readiness never leaks connection details.

namespace Event.ControlPlane.MigrationService;

internal enum MigrationRunStatus
{
    Pending,
    Running,
    Succeeded,
    Failed
}

internal sealed class MigrationState
{
    private readonly Lock _lock = new();

    public MigrationRunStatus Status { get; private set; } = MigrationRunStatus.Pending;

    public void MarkRunning() => Set(MigrationRunStatus.Running);

    public void MarkSucceeded() => Set(MigrationRunStatus.Succeeded);

    public void MarkFailed() => Set(MigrationRunStatus.Failed);

    private void Set(MigrationRunStatus status)
    {
        lock (_lock)
        {
            Status = status;
        }
    }
}
