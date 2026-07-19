// ABOUTME: Carries only the current circuit's opaque protected-ticket reference through inbound async work.
// ABOUTME: Restores nested and parallel activity state without retaining access or refresh tokens.

namespace Event.ControlPlane.Blazor.Authentication;

internal sealed class CircuitSessionAccessor
{
    private readonly AsyncLocal<SessionHolder?> _current = new();

    internal CircuitSessionReference? Current =>
        _current.Value is { IsActive: true, Session.IsActive: true } holder
            ? holder.Session.Reference
            : null;

    internal CircuitSession CreateSession(CircuitSessionReference reference) =>
        new(reference);

    internal IDisposable BeginActivity(CircuitSessionReference? reference)
    {
        var session = reference is { IsValid: true } current
            ? CreateSession(current)
            : null;
        return BeginActivity(session);
    }

    internal IDisposable BeginActivity(CircuitSession? session)
    {
        var previous = _current.Value;
        var installed = session is { IsActive: true }
            ? new SessionHolder(session)
            : null;
        _current.Value = installed;
        return new ActivityScope(_current, installed, previous);
    }

    internal sealed class CircuitSession(CircuitSessionReference reference)
    {
        private int _active = reference.IsValid ? 1 : 0;

        internal CircuitSessionReference Reference { get; } = reference;
        internal bool IsActive => Volatile.Read(ref _active) == 1;
        internal void Revoke() => Interlocked.Exchange(ref _active, 0);
    }

    private sealed class SessionHolder(CircuitSession session)
    {
        private int _active = 1;

        internal CircuitSession Session { get; } = session;
        internal bool IsActive => Volatile.Read(ref _active) == 1;
        internal void Revoke() => Interlocked.Exchange(ref _active, 0);
    }

    private sealed class ActivityScope(
        AsyncLocal<SessionHolder?> current,
        SessionHolder? installed,
        SessionHolder? previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            installed?.Revoke();
            current.Value = previous;
        }
    }
}
