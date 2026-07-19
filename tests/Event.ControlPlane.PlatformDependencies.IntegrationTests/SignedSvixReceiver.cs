// ABOUTME: Hosts a bounded real HTTP receiver for self-hosted Svix delivery verification.
// ABOUTME: Verifies exact raw-body signatures and deduplicates repeated stable event identities.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Event.ControlPlane.PlatformDependencies.IntegrationTests;

internal sealed class SignedSvixReceiver : IAsyncDisposable
{
    private const int MaximumPayloadBytes = 65_536;
    private static readonly TimeSpan TimestampTolerance = TimeSpan.FromMinutes(5);
    private readonly WebApplication _application;
    private readonly Lock _gate = new();
    private readonly HashSet<Guid> _appliedEvents = [];
    private readonly TaskCompletionSource<Guid> _firstDelivery = new(
        TaskCreationOptions.RunContinuationsAsynchronously);
    private CapturedDelivery? _capturedDelivery;
    private string _lastRejection = "no_request";
    private string? _signingSecret;
    private int _deliveryAttempts;

    private SignedSvixReceiver(WebApplication application)
    {
        _application = application;
    }

    internal Uri ProviderUrl { get; private set; } = null!;
    internal Uri LocalUrl { get; private set; } = null!;

    internal int DeliveryAttempts
    {
        get
        {
            lock (_gate)
            {
                return _deliveryAttempts;
            }
        }
    }

    internal int AppliedEventCount
    {
        get
        {
            lock (_gate)
            {
                return _appliedEvents.Count;
            }
        }
    }

    internal static async Task<SignedSvixReceiver> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.ConfigureKestrel(options => options.ListenAnyIP(0));
        builder.Logging.ClearProviders();
        WebApplication application = builder.Build();
        var receiver = new SignedSvixReceiver(application);
        application.MapPost(
            "/webhooks",
            async (HttpContext context) => await receiver.ReceiveAsync(context));
        await application.StartAsync();

        var boundAddress = new Uri(application.Urls.Single());
        receiver.LocalUrl = new Uri($"http://127.0.0.1:{boundAddress.Port}/webhooks");
        receiver.ProviderUrl = new Uri($"http://host.docker.internal:{boundAddress.Port}/webhooks");
        return receiver;
    }

    internal void SetSigningSecret(string signingSecret)
    {
        if (string.IsNullOrWhiteSpace(signingSecret))
        {
            throw new ArgumentException("The signing secret is required.", nameof(signingSecret));
        }

        lock (_gate)
        {
            _signingSecret = signingSecret;
        }
    }

    internal async Task WaitForFirstDeliveryAsync(Guid expectedEventId)
    {
        Guid deliveredEventId;
        try
        {
            deliveredEventId = await _firstDelivery.Task.WaitAsync(TimeSpan.FromSeconds(30));
        }
        catch (TimeoutException exception)
        {
            string rejection;
            lock (_gate)
            {
                rejection = _lastRejection;
            }

            throw new TimeoutException($"Svix receiver result: {rejection}.", exception);
        }

        if (deliveredEventId != expectedEventId)
        {
            throw new InvalidOperationException("Svix delivered an unexpected event identity.");
        }
    }

    internal async Task ReplayCapturedDeliveryAsync()
    {
        CapturedDelivery delivery;
        lock (_gate)
        {
            delivery = _capturedDelivery
                ?? throw new InvalidOperationException("No verified delivery has been captured.");
        }

        using var client = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, LocalUrl)
        {
            Content = new ByteArrayContent(delivery.Body)
        };
        request.Content.Headers.ContentType = new("application/json");
        foreach ((string name, string value) in delivery.Headers)
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        using HttpResponseMessage response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
    }

    public async ValueTask DisposeAsync() => await _application.DisposeAsync();

    private async Task<IResult> ReceiveAsync(HttpContext context)
    {
        if (context.Request.ContentLength > MaximumPayloadBytes)
        {
            return Reject("payload_too_large", StatusCodes.Status413PayloadTooLarge);
        }

        await using var bodyStream = new MemoryStream();
        await context.Request.Body.CopyToAsync(bodyStream, context.RequestAborted);
        if (bodyStream.Length > MaximumPayloadBytes)
        {
            return Reject("payload_too_large", StatusCodes.Status413PayloadTooLarge);
        }

        byte[] body = bodyStream.ToArray();
        string? signingSecret;
        lock (_gate)
        {
            signingSecret = _signingSecret;
        }

        if (signingSecret is null
            || !TryVerify(body, context.Request.Headers, signingSecret, out var verifiedHeaders))
        {
            return Reject("signature_invalid", StatusCodes.Status400BadRequest);
        }

        Guid eventId;
        try
        {
            using JsonDocument document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("eventId", out JsonElement eventProperty)
                || !eventProperty.TryGetGuid(out eventId))
            {
                return Reject("event_id_invalid", StatusCodes.Status400BadRequest);
            }
        }
        catch (JsonException)
        {
            return Reject("json_invalid", StatusCodes.Status400BadRequest);
        }

        lock (_gate)
        {
            _deliveryAttempts++;
            _appliedEvents.Add(eventId);
            _capturedDelivery ??= new CapturedDelivery(body, verifiedHeaders);
        }

        _firstDelivery.TrySetResult(eventId);
        return Results.NoContent();
    }

    private IResult Reject(string code, int statusCode)
    {
        lock (_gate)
        {
            _lastRejection = code;
        }

        return Results.StatusCode(statusCode);
    }

    private static bool TryVerify(
        ReadOnlySpan<byte> body,
        IHeaderDictionary headers,
        string signingSecret,
        out IReadOnlyDictionary<string, string> verifiedHeaders)
    {
        foreach (string prefix in new[] { "svix", "webhook" })
        {
            string idName = $"{prefix}-id";
            string timestampName = $"{prefix}-timestamp";
            string signatureName = $"{prefix}-signature";
            string id = headers[idName].ToString();
            string timestamp = headers[timestampName].ToString();
            string signature = headers[signatureName].ToString();
            if (string.IsNullOrWhiteSpace(id)
                || !long.TryParse(timestamp, NumberStyles.Integer, CultureInfo.InvariantCulture, out long unixTime)
                || string.IsNullOrWhiteSpace(signature))
            {
                continue;
            }

            DateTimeOffset signedAt;
            try
            {
                signedAt = DateTimeOffset.FromUnixTimeSeconds(unixTime);
            }
            catch (ArgumentOutOfRangeException)
            {
                continue;
            }

            DateTimeOffset now = DateTimeOffset.UtcNow;
            if (signedAt < now.Subtract(TimestampTolerance)
                || signedAt > now.Add(TimestampTolerance)
                || !MatchesSignature(id, timestamp, body, signingSecret, signature))
            {
                continue;
            }

            verifiedHeaders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [idName] = id,
                [timestampName] = timestamp,
                [signatureName] = signature
            };
            return true;
        }

        verifiedHeaders = new Dictionary<string, string>();
        return false;
    }

    private static bool MatchesSignature(
        string messageId,
        string timestamp,
        ReadOnlySpan<byte> body,
        string signingSecret,
        string signatureHeader)
    {
        try
        {
            string encodedSecret = signingSecret.StartsWith("whsec_", StringComparison.Ordinal)
                ? signingSecret["whsec_".Length..]
                : signingSecret;
            byte[] prefix = Encoding.UTF8.GetBytes($"{messageId}.{timestamp}.");
            byte[] signedContent = new byte[prefix.Length + body.Length];
            prefix.CopyTo(signedContent, 0);
            body.CopyTo(signedContent.AsSpan(prefix.Length));
            byte[] expected = HMACSHA256.HashData(
                Convert.FromBase64String(encodedSecret),
                signedContent);

            foreach (string part in signatureHeader.Split(
                ' ',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string[] segments = part.Split(',', 2, StringSplitOptions.TrimEntries);
                if (segments.Length != 2 || segments[0] != "v1")
                {
                    continue;
                }

                byte[] supplied;
                try
                {
                    supplied = Convert.FromBase64String(segments[1]);
                }
                catch (FormatException)
                {
                    continue;
                }

                if (supplied.Length == expected.Length
                    && CryptographicOperations.FixedTimeEquals(supplied, expected))
                {
                    return true;
                }
            }
        }
        catch (FormatException)
        {
        }

        return false;
    }

    private sealed record CapturedDelivery(
        byte[] Body,
        IReadOnlyDictionary<string, string> Headers);
}
