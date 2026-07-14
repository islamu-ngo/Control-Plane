// ABOUTME: Catches interactive fleet-shell rendering failures without exposing exception details.
// ABOUTME: Assigns a safe correlation identifier and recovers only after explicit route navigation.

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Event.ControlPlane.Blazor.Components;

public sealed class SafeErrorBoundary : ErrorBoundary
{
    [Inject]
    private ILogger<SafeErrorBoundary> Logger { get; set; } = null!;

    public string? CorrelationId { get; private set; }

    protected override Task OnErrorAsync(Exception exception)
    {
        CorrelationId = Guid.CreateVersion7().ToString("N");
        Logger.LogError(
            "Unhandled fleet-shell component failure. CorrelationId {CorrelationId}",
            CorrelationId);
        return Task.CompletedTask;
    }

    public void RecoverForNavigation()
    {
        CorrelationId = null;
        Recover();
    }
}
