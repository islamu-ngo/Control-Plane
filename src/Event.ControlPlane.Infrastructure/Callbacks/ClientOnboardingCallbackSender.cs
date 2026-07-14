// ABOUTME: Validates public callback DNS targets and sends canonical HMAC-SHA256 onboarding payloads.
// ABOUTME: Disables proxies, redirects, and cookies while bounding connection time, headers, and response bodies.

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Features.Onboarding;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Onboarding;

namespace Event.ControlPlane.Infrastructure.Callbacks;

internal sealed class CallbackEndpointPolicy : ICallbackEndpointPolicy
{
    public async Task<bool> IsAllowedAsync(Uri endpoint, CancellationToken cancellationToken)
    {
        try
        {
            CallbackEndpointGuard.RequireSafeShape(endpoint, nameof(endpoint));
            var addresses = IPAddress.TryParse(endpoint.Host, out var literal)
                ? [literal]
                : await Dns.GetHostAddressesAsync(endpoint.DnsSafeHost, cancellationToken);
            return addresses.Length > 0 && addresses.All(CallbackEndpointGuard.IsPublicAddress);
        }
        catch (Exception exception) when (exception is ArgumentException or SocketException)
        {
            return false;
        }
    }
}

internal sealed class ClientOnboardingCallbackSender(
    IHttpClientFactory httpClientFactory,
    ICallbackSigningSecretStore signingSecrets,
    ICallbackEndpointPolicy endpointPolicy,
    IClock clock)
    : IClientOnboardingCallbackSender
{
    internal const string HttpClientName = "client-onboarding-callback";
    internal const int MaximumResponseBytes = 4_096;
    internal static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    public async Task<CallbackSendResult> SendAsync(
        CallbackSubscription subscription,
        ClientOnboardingCallbackDelivery delivery,
        CancellationToken cancellationToken)
    {
        if (subscription.Id != delivery.SubscriptionId
            || subscription.PartnerAccountId != delivery.PartnerAccountId
            || subscription.CustomerAccountId != delivery.CustomerAccountId
            || subscription.Status != CallbackSubscriptionStatus.Active)
        {
            return Failure(subscription, true, "callback_subscription_inactive");
        }

        if (!await endpointPolicy.IsAllowedAsync(subscription.Endpoint, cancellationToken))
        {
            return Failure(subscription, true, "callback_endpoint_not_allowed");
        }

        return await signingSecrets.UseAsync(
            new CallbackSigningSecretReference(subscription.SigningSecretReference),
            (secret, token) => SendProtectedAsync(subscription, delivery, secret, token),
            cancellationToken);
    }

    private async Task<CallbackSendResult> SendProtectedAsync(
        CallbackSubscription subscription,
        ClientOnboardingCallbackDelivery delivery,
        ReadOnlyMemory<char> secret,
        CancellationToken cancellationToken)
    {
        var timestamp = clock.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var signature = Sign(
            secret.Span,
            delivery.SchemaVersion,
            subscription.SigningKeyId,
            subscription.SigningKeyVersion,
            delivery.EventId,
            timestamp,
            delivery.Payload);
        using var request = new HttpRequestMessage(HttpMethod.Post, subscription.Endpoint);
        request.Headers.TryAddWithoutValidation(
            "X-Control-Plane-Schema-Version",
            delivery.SchemaVersion.ToString(CultureInfo.InvariantCulture));
        request.Headers.TryAddWithoutValidation(
            "X-Control-Plane-Key-Id",
            subscription.SigningKeyId.ToString("D"));
        request.Headers.TryAddWithoutValidation(
            "X-Control-Plane-Key-Version",
            subscription.SigningKeyVersion.ToString(CultureInfo.InvariantCulture));
        request.Headers.TryAddWithoutValidation(
            "X-Control-Plane-Event-Id",
            delivery.EventId.ToString("D"));
        request.Headers.TryAddWithoutValidation("X-Control-Plane-Timestamp", timestamp);
        request.Headers.TryAddWithoutValidation("X-Control-Plane-Signature", $"v1={signature}");
        request.Content = new ByteArrayContent(Encoding.UTF8.GetBytes(delivery.Payload));
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(RequestTimeout);
        try
        {
            using var response = await httpClientFactory.CreateClient(HttpClientName).SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                timeout.Token);
            if (!await HasBoundedBodyAsync(response, timeout.Token))
            {
                return Failure(subscription, true, "callback_response_too_large");
            }

            if (response.IsSuccessStatusCode)
            {
                return new CallbackSendResult(
                    true,
                    false,
                    null,
                    subscription.SigningKeyId,
                    subscription.SigningKeyVersion);
            }

            var statusCode = (int)response.StatusCode;
            var transient = statusCode is 408 or 429 || statusCode >= 500;
            return Failure(
                subscription,
                !transient,
                transient ? "callback_http_transient" : "callback_http_rejected");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Failure(subscription, false, "callback_timeout");
        }
        catch (HttpRequestException exception)
        {
            var privateTarget = exception is CallbackEndpointRejectedException
                || exception.InnerException is CallbackEndpointRejectedException;
            return Failure(
                subscription,
                privateTarget,
                privateTarget ? "callback_endpoint_not_allowed" : "callback_transport_failure");
        }
    }

    internal static string Sign(
        ReadOnlySpan<char> secret,
        int schemaVersion,
        Guid signingKeyId,
        int signingKeyVersion,
        Guid eventId,
        string timestamp,
        string payload)
    {
        var canonical = string.Create(
            CultureInfo.InvariantCulture,
            $"{schemaVersion}\n{signingKeyId:D}\n{signingKeyVersion}\n{eventId:D}\n{timestamp}\n{payload}");
        var key = new byte[Encoding.UTF8.GetByteCount(secret)];
        var body = Encoding.UTF8.GetBytes(canonical);
        Encoding.UTF8.GetBytes(secret, key);
        try
        {
            return Convert.ToHexString(HMACSHA256.HashData(key, body)).ToLowerInvariant();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    internal static SocketsHttpHandler CreatePrimaryHandler() => new()
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = false,
        ConnectTimeout = RequestTimeout,
        MaxResponseHeadersLength = 16,
        MaxResponseDrainSize = MaximumResponseBytes,
        ResponseDrainTimeout = TimeSpan.FromSeconds(1),
        ConnectCallback = ConnectPublicAsync
    };

    private static async ValueTask<Stream> ConnectPublicAsync(
        SocketsHttpConnectionContext context,
        CancellationToken cancellationToken)
    {
        var addresses = IPAddress.TryParse(context.DnsEndPoint.Host, out var literal)
            ? [literal]
            : await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken);
        if (addresses.Length == 0 || addresses.Any(address => !CallbackEndpointGuard.IsPublicAddress(address)))
        {
            throw new CallbackEndpointRejectedException();
        }

        Exception? lastFailure = null;
        foreach (var address in addresses)
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
            {
                NoDelay = true
            };
            try
            {
                await socket.ConnectAsync(
                    new IPEndPoint(address, context.DnsEndPoint.Port),
                    cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (Exception exception) when (exception is SocketException or OperationCanceledException)
            {
                socket.Dispose();
                lastFailure = exception;
                if (exception is OperationCanceledException)
                {
                    throw;
                }
            }
        }

        throw new HttpRequestException("The callback endpoint connection failed.", lastFailure);
    }

    private static async Task<bool> HasBoundedBodyAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength > MaximumResponseBytes)
        {
            return false;
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var buffer = new byte[MaximumResponseBytes + 1];
        var total = 0;
        while (total < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(total), cancellationToken);
            if (read == 0)
            {
                return true;
            }

            total += read;
        }

        return false;
    }

    private static CallbackSendResult Failure(
        CallbackSubscription subscription,
        bool permanent,
        string code) =>
        new(
            false,
            permanent,
            code,
            subscription.SigningKeyId,
            subscription.SigningKeyVersion);

    private sealed class CallbackEndpointRejectedException()
        : HttpRequestException("The callback endpoint resolved to a non-public address.");
}
