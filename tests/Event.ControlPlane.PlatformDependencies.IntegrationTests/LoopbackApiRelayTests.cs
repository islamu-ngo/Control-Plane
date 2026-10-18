// ABOUTME: Proves the test-only API relay preserves bytes and owns outage cleanup.
// ABOUTME: Covers forwarding, active-connection blocking, resume, disposal, and URL rejection.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;

namespace Event.ControlPlane.PlatformDependencies.IntegrationTests;

public sealed class LoopbackApiRelayTests
{
    [Test]
    public async Task Relay_ForwardsMethodBodyAndAuthorizationBytes()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var upstream = StartListener(out Uri upstreamUri);
        Task<string> captured = CaptureHttpRequestAsync(upstream, deadline.Token);
        await using var relay = LoopbackApiRelay.Start();
        relay.SetUpstream(upstreamUri);
        relay.Resume();
        using var client = new HttpClient { BaseAddress = relay.ListenUri };
        using var request = new HttpRequestMessage(HttpMethod.Post, "resource?mode=relay")
        {
            Content = new StringContent("{\"value\":42}", Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "opaque-test-token");

        using HttpResponseMessage response = await client.SendAsync(request, deadline.Token);
        string rawRequest = await captured;

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Created);
        await Assert.That(rawRequest).Contains("POST /resource?mode=relay HTTP/1.1");
        await Assert.That(rawRequest).Contains("Authorization: Bearer opaque-test-token");
        await Assert.That(rawRequest).Contains("{\"value\":42}");
    }

    [Test]
    public async Task Block_ClosesActiveSocketsRejectsNewConnectionsAndResumeForwardsAgain()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var upstream = StartListener(out Uri upstreamUri);
        await using var relay = LoopbackApiRelay.Start();
        relay.SetUpstream(upstreamUri);
        relay.Resume();
        using var activeClient = new TcpClient();
        await activeClient.ConnectAsync(
            IPAddress.Loopback,
            relay.ListenUri.Port,
            deadline.Token);
        using TcpClient activeUpstream = await upstream.AcceptTcpClientAsync(deadline.Token);
        await WaitForConnectionCountAsync(relay, expected: 1, deadline.Token);

        relay.Block();

        await AssertConnectionClosedAsync(activeClient, deadline.Token);
        using var blockedClient = new TcpClient();
        await blockedClient.ConnectAsync(
            IPAddress.Loopback,
            relay.ListenUri.Port,
            deadline.Token);
        await AssertConnectionClosedAsync(blockedClient, deadline.Token);

        relay.Resume();
        using var resumedClient = new TcpClient();
        await resumedClient.ConnectAsync(
            IPAddress.Loopback,
            relay.ListenUri.Port,
            deadline.Token);
        using TcpClient resumedUpstream = await upstream.AcceptTcpClientAsync(deadline.Token);
        await resumedClient.GetStream().WriteAsync(new byte[] { 73 }, deadline.Token);
        var received = new byte[1];
        int count = await resumedUpstream.GetStream().ReadAsync(received, deadline.Token);

        await Assert.That(count).IsEqualTo(1);
        await Assert.That(received[0]).IsEqualTo((byte)73);
    }

    [Test]
    public async Task Relay_RejectsUnsafeUpstreamsAndDisposeClosesTheListener()
    {
        var relay = LoopbackApiRelay.Start();
        int port = relay.ListenUri.Port;

        await Assert.That(() => relay.SetUpstream(new Uri("https://127.0.0.1:7101/")))
            .Throws<ArgumentException>();
        await Assert.That(() => relay.SetUpstream(new Uri("http://example.com:7101/")))
            .Throws<ArgumentException>();
        await Assert.That(() => relay.Resume()).Throws<InvalidOperationException>();

        await relay.DisposeAsync();
        await relay.DisposeAsync();
        await Assert.That(async () =>
            {
                using var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, port);
            })
            .Throws<SocketException>();
    }

    private static TcpListener StartListener(out Uri uri)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        uri = new Uri($"http://127.0.0.1:{port}/");
        return listener;
    }

    private static async Task<string> CaptureHttpRequestAsync(
        TcpListener listener,
        CancellationToken cancellationToken)
    {
        using TcpClient client = await listener.AcceptTcpClientAsync(cancellationToken);
        NetworkStream stream = client.GetStream();
        using var request = new MemoryStream();
        var buffer = new byte[4_096];
        int expectedLength = int.MaxValue;
        while (request.Length < expectedLength)
        {
            int count = await stream.ReadAsync(buffer, cancellationToken);
            if (count == 0)
            {
                break;
            }

            request.Write(buffer, 0, count);
            string snapshot = Encoding.UTF8.GetString(request.ToArray());
            int headerEnd = snapshot.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (headerEnd >= 0)
            {
                int contentLength = ParseContentLength(snapshot[..headerEnd]);
                expectedLength = Encoding.UTF8.GetByteCount(snapshot[..(headerEnd + 4)])
                    + contentLength;
            }
        }

        byte[] response = Encoding.ASCII.GetBytes(
            "HTTP/1.1 201 Created\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(response, cancellationToken);
        return Encoding.UTF8.GetString(request.ToArray());
    }

    private static int ParseContentLength(string headers)
    {
        string? value = headers.Split("\r\n", StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(line => line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))?
            .Split(':', 2)[1]
            .Trim();
        return int.TryParse(value, out int contentLength) ? contentLength : 0;
    }

    private static async Task WaitForConnectionCountAsync(
        LoopbackApiRelay relay,
        int expected,
        CancellationToken cancellationToken)
    {
        while (relay.ActiveConnectionCount != expected)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken);
        }
    }

    private static async Task AssertConnectionClosedAsync(
        TcpClient client,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[1];
        int count = await client.GetStream().ReadAsync(buffer, cancellationToken);
        await Assert.That(count).IsEqualTo(0);
    }
}
