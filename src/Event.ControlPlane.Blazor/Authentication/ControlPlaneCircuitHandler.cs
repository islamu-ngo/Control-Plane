// ABOUTME: Captures the protected-ticket identity for one Interactive Server circuit.
// ABOUTME: Projects that opaque reference only while a circuit inbound activity is executing.

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace Event.ControlPlane.Blazor.Authentication;

internal sealed class ControlPlaneCircuitHandler(
    IHttpContextAccessor httpContextAccessor,
    CircuitSessionAccessor sessions,
    ILogger<ControlPlaneCircuitHandler> logger) : CircuitHandler
{
    private CircuitSessionAccessor.CircuitSession? _session;

    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken) =>
        CaptureAsync(circuit.Id, cancellationToken);

    public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken cancellationToken) =>
        _session is null
            ? CaptureAsync(circuit.Id, cancellationToken)
            : Task.CompletedTask;

    public override Task OnCircuitClosedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        Clear(circuit.Id);
        return Task.CompletedTask;
    }

    public override Func<CircuitInboundActivityContext, Task> CreateInboundActivityHandler(
        Func<CircuitInboundActivityContext, Task> next) =>
        async context =>
        {
            using var activity = BeginActivity();
            await next(context);
        };

    internal async Task CaptureAsync(string circuitId, CancellationToken cancellationToken)
    {
        _session?.Revoke();
        _session = null;
        var context = httpContextAccessor.HttpContext;
        if (context is null)
        {
            return;
        }

        try
        {
            var authentication = await context.AuthenticateAsync(
                CookieAuthenticationDefaults.AuthenticationScheme);
            if (authentication.Succeeded
                && authentication.Ticket is { } ticket
                && CircuitSessionReference.TryCreate(ticket, circuitId, out var session))
            {
                _session = sessions.CreateSession(session);
            }
        }
        catch (Exception exception) when (
            exception is not OperationCanceledException
            || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(
                "Interactive authentication session capture failed with {FailureType}.",
                exception.GetType().Name);
        }
    }

    internal IDisposable BeginActivity() => sessions.BeginActivity(_session);

    internal void Clear(string circuitId)
    {
        if (_session is { } session
            && string.Equals(session.Reference.CircuitId, circuitId, StringComparison.Ordinal))
        {
            session.Revoke();
            _session = null;
        }
    }
}
