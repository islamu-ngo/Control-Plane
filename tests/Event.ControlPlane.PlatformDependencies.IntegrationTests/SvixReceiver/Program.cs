// ABOUTME: Hosts a bounded graph-local receiver for real Svix delivery verification.
// ABOUTME: Stores only delivery count, event identity, and the exact-body SHA-256 digest.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

const int MaximumPayloadBytes = 65_536;
const int MaximumSecretBytes = 512;
var builder = WebApplication.CreateSlimBuilder(args);
builder.Logging.ClearProviders();
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = MaximumPayloadBytes);
var state = new ReceiverState();
var app = builder.Build();

app.MapGet("/health", () => Results.Ok());
app.MapGet("/control/state", () => Results.Json(state.Snapshot()));
app.MapPost("/control/signing-secret", async (HttpRequest request) =>
{
    byte[]? body = await ReadBodyAsync(request, MaximumSecretBytes);
    if (body is null)
    {
        return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
    }

    try
    {
        state.SetSigningSecret(Encoding.UTF8.GetString(body));
        return Results.NoContent();
    }
    catch (FormatException)
    {
        return Results.BadRequest();
    }
    catch (ArgumentException)
    {
        return Results.BadRequest();
    }
});
app.MapPost("/webhooks", async (HttpRequest request) =>
{
    byte[]? body = await ReadBodyAsync(request, MaximumPayloadBytes);
    if (body is null)
    {
        return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
    }

    if (!state.TryGetSigningKey(out byte[] signingKey))
    {
        return Results.BadRequest();
    }

    try
    {
        if (!SvixSignature.Verify(body, request.Headers, signingKey))
        {
            return Results.BadRequest();
        }
    }
    finally
    {
        CryptographicOperations.ZeroMemory(signingKey);
    }

    Guid eventId;
    try
    {
        using JsonDocument document = JsonDocument.Parse(body);
        if (document.RootElement.ValueKind != JsonValueKind.Object
            || !document.RootElement.TryGetProperty("eventId", out JsonElement eventProperty)
            || !eventProperty.TryGetGuid(out eventId))
        {
            return Results.BadRequest();
        }
    }
    catch (JsonException)
    {
        return Results.BadRequest();
    }

    state.RecordDelivery(eventId, Convert.ToHexString(SHA256.HashData(body)));
    return Results.NoContent();
});

app.Run();

static async Task<byte[]?> ReadBodyAsync(HttpRequest request, int maximumBytes)
{
    if (request.ContentLength > maximumBytes)
    {
        return null;
    }

    await using var body = new MemoryStream();
    byte[] buffer = new byte[Math.Min(maximumBytes + 1, 4_096)];
    while (true)
    {
        int read = await request.Body.ReadAsync(buffer);
        if (read == 0)
        {
            return body.ToArray();
        }

        if (body.Length + read > maximumBytes)
        {
            return null;
        }

        await body.WriteAsync(buffer.AsMemory(0, read));
    }
}

internal sealed class ReceiverState
{
    private readonly Lock _gate = new();
    private byte[]? _signingKey;
    private int _deliveryCount;
    private Guid? _eventId;
    private string? _bodySha256;

    internal void SetSigningSecret(string signingSecret)
    {
        if (string.IsNullOrWhiteSpace(signingSecret))
        {
            throw new ArgumentException("A signing secret is required.", nameof(signingSecret));
        }

        string encodedSecret = signingSecret.StartsWith("whsec_", StringComparison.Ordinal)
            ? signingSecret["whsec_".Length..]
            : signingSecret;
        byte[] signingKey = Convert.FromBase64String(encodedSecret);
        if (signingKey.Length is < 16 or > 128)
        {
            CryptographicOperations.ZeroMemory(signingKey);
            throw new ArgumentException("The signing secret length is invalid.", nameof(signingSecret));
        }

        lock (_gate)
        {
            if (_signingKey is not null)
            {
                CryptographicOperations.ZeroMemory(_signingKey);
            }

            _signingKey = signingKey;
        }
    }

    internal bool TryGetSigningKey(out byte[] signingKey)
    {
        lock (_gate)
        {
            signingKey = _signingKey?.ToArray() ?? [];
            return signingKey.Length > 0;
        }
    }

    internal void RecordDelivery(Guid eventId, string bodySha256)
    {
        lock (_gate)
        {
            _deliveryCount++;
            _eventId ??= eventId;
            _bodySha256 ??= bodySha256;
        }
    }

    internal ReceiverSnapshot Snapshot()
    {
        lock (_gate)
        {
            return new ReceiverSnapshot(_deliveryCount, _eventId, _bodySha256);
        }
    }
}

internal static class SvixSignature
{
    private static readonly TimeSpan TimestampTolerance = TimeSpan.FromMinutes(5);

    internal static bool Verify(byte[] body, IHeaderDictionary headers, byte[] signingKey)
    {
        foreach (string prefix in new[] { "svix", "webhook" })
        {
            string id = headers[$"{prefix}-id"].ToString();
            string timestamp = headers[$"{prefix}-timestamp"].ToString();
            string signature = headers[$"{prefix}-signature"].ToString();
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
                || !Matches(id, timestamp, body, signingKey, signature))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private static bool Matches(
        string messageId,
        string timestamp,
        byte[] body,
        byte[] signingKey,
        string signatureHeader)
    {
        byte[] prefix = Encoding.UTF8.GetBytes($"{messageId}.{timestamp}.");
        byte[] signedContent = new byte[prefix.Length + body.Length];
        prefix.CopyTo(signedContent, 0);
        body.CopyTo(signedContent, prefix.Length);
        byte[] expected = HMACSHA256.HashData(signingKey, signedContent);

        foreach (string part in signatureHeader.Split(
                     ' ',
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] segments = part.Split(',', 2, StringSplitOptions.TrimEntries);
            if (segments.Length != 2 || segments[0] != "v1")
            {
                continue;
            }

            try
            {
                byte[] supplied = Convert.FromBase64String(segments[1]);
                if (supplied.Length == expected.Length
                    && CryptographicOperations.FixedTimeEquals(supplied, expected))
                {
                    return true;
                }
            }
            catch (FormatException)
            {
            }
        }

        return false;
    }
}

internal sealed record ReceiverSnapshot(int DeliveryCount, Guid? EventId, string? BodySha256);
