// ABOUTME: Provides a test-only loopback TCP seam between the production BFF and API.
// ABOUTME: Blocks dependency traffic by closing only relay-owned sockets without parsing or logging HTTP.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace Event.ControlPlane.PlatformDependencies.IntegrationTests;

internal sealed class LoopbackApiRelay : IAsyncDisposable
{
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan DisposeTimeout = TimeSpan.FromSeconds(10);
    private readonly ConcurrentDictionary<long, RelaySockets> _connections = new();
    private readonly ConcurrentDictionary<long, Task> _connectionTasks = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly TcpListener _listener;
    private readonly Task _acceptLoop;
    private IPEndPoint? _upstream;
    private long _nextConnectionId;
    private int _blocked = 1;
    private int _disposed;

    private LoopbackApiRelay()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        var endpoint = (IPEndPoint)_listener.LocalEndpoint;
        ListenUri = new Uri($"http://127.0.0.1:{endpoint.Port}/");
        _acceptLoop = AcceptConnectionsAsync(_lifetime.Token);
    }

    internal Uri ListenUri { get; }
    internal bool IsBlocked => Volatile.Read(ref _blocked) != 0;
    internal int ActiveConnectionCount => _connections.Count;

    internal static LoopbackApiRelay Start() => new();

    internal void SetUpstream(Uri upstream)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (!upstream.IsAbsoluteUri
            || upstream.Scheme != Uri.UriSchemeHttp
            || !upstream.IsLoopback
            || !string.IsNullOrEmpty(upstream.UserInfo)
            || upstream.Port <= 0)
        {
            throw new ArgumentException(
                "The API relay upstream must be an absolute loopback HTTP URL.",
                nameof(upstream));
        }

        IPAddress address = IPAddress.TryParse(upstream.Host, out IPAddress? parsed)
            ? parsed
            : IPAddress.Loopback;
        Volatile.Write(ref _upstream, new IPEndPoint(address, upstream.Port));
    }

    internal void Block()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        Interlocked.Exchange(ref _blocked, 1);
        foreach (RelaySockets connection in _connections.Values)
        {
            connection.Close();
        }
    }

    internal void Resume()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (Volatile.Read(ref _upstream) is null)
        {
            throw new InvalidOperationException("The API relay upstream is not configured.");
        }

        Interlocked.Exchange(ref _blocked, 0);
    }

    private async Task AcceptConnectionsAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                TcpClient downstream = await _listener.AcceptTcpClientAsync(cancellationToken);
                downstream.NoDelay = true;
                IPEndPoint? upstream = Volatile.Read(ref _upstream);
                if (IsBlocked || upstream is null)
                {
                    downstream.Dispose();
                    continue;
                }

                long connectionId = Interlocked.Increment(ref _nextConnectionId);
                var sockets = new RelaySockets(downstream);
                if (!_connections.TryAdd(connectionId, sockets) || IsBlocked)
                {
                    _connections.TryRemove(connectionId, out _);
                    sockets.Close();
                    continue;
                }

                Task task = RelayAsync(sockets, upstream, cancellationToken);
                _connectionTasks[connectionId] = task;
                _ = ObserveConnectionAsync(connectionId, task);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (SocketException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private async Task ObserveConnectionAsync(long connectionId, Task task)
    {
        try
        {
            await task;
        }
        finally
        {
            if (_connections.TryRemove(connectionId, out RelaySockets? sockets))
            {
                sockets.Close();
            }

            _connectionTasks.TryRemove(connectionId, out _);
        }
    }

    private static async Task RelayAsync(
        RelaySockets sockets,
        IPEndPoint upstreamEndpoint,
        CancellationToken cancellationToken)
    {
        var upstream = new TcpClient(upstreamEndpoint.AddressFamily) { NoDelay = true };
        if (!sockets.AttachUpstream(upstream))
        {
            return;
        }

        try
        {
            using var connectDeadline = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken);
            connectDeadline.CancelAfter(ConnectTimeout);
            await upstream.ConnectAsync(
                upstreamEndpoint.Address,
                upstreamEndpoint.Port,
                connectDeadline.Token);

            NetworkStream downstreamStream = sockets.Downstream.GetStream();
            NetworkStream upstreamStream = upstream.GetStream();
            Task request = downstreamStream.CopyToAsync(upstreamStream, cancellationToken);
            Task response = upstreamStream.CopyToAsync(downstreamStream, cancellationToken);
            await Task.WhenAny(request, response);
            sockets.Close();
            await IgnoreExpectedRelayFailureAsync(request);
            await IgnoreExpectedRelayFailureAsync(response);
        }
        catch (Exception exception) when (
            exception is IOException
                or SocketException
                or OperationCanceledException
                or ObjectDisposedException)
        {
            sockets.Close();
        }
    }

    private static async Task IgnoreExpectedRelayFailureAsync(Task task)
    {
        try
        {
            await task;
        }
        catch (Exception exception) when (
            exception is IOException
                or SocketException
                or OperationCanceledException
                or ObjectDisposedException)
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        Interlocked.Exchange(ref _blocked, 1);
        _lifetime.Cancel();
        _listener.Stop();
        foreach (RelaySockets connection in _connections.Values)
        {
            connection.Close();
        }

        await _acceptLoop.WaitAsync(DisposeTimeout);
        await Task.WhenAll(_connectionTasks.Values).WaitAsync(DisposeTimeout);
        _lifetime.Dispose();
    }

    private sealed class RelaySockets(TcpClient downstream)
    {
        private readonly object _gate = new();
        private TcpClient? _upstream;
        private bool _closed;

        internal TcpClient Downstream { get; } = downstream;

        internal bool AttachUpstream(TcpClient upstream)
        {
            lock (_gate)
            {
                if (_closed)
                {
                    upstream.Dispose();
                    return false;
                }

                _upstream = upstream;
                return true;
            }
        }

        internal void Close()
        {
            lock (_gate)
            {
                if (_closed)
                {
                    return;
                }

                _closed = true;
                Downstream.Dispose();
                _upstream?.Dispose();
            }
        }
    }
}
