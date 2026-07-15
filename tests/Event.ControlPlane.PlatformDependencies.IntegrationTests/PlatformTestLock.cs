// ABOUTME: Serializes real AppHost scenarios that share fixed development provider ports.
// ABOUTME: Prevents one isolated fixture teardown from disrupting another provider graph.

namespace Event.ControlPlane.PlatformDependencies.IntegrationTests;

internal static class PlatformTestLock
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    internal static async Task<IAsyncDisposable> AcquireAsync()
    {
        await Gate.WaitAsync();
        return new Lease();
    }

    private sealed class Lease : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            Gate.Release();
            return ValueTask.CompletedTask;
        }
    }
}
