// ABOUTME: Buffers generated Coolify responses only up to a configured server-side safety limit.
// ABOUTME: Prevents chunked or misleading provider payloads from causing unbounded client allocations.

using System.Buffers;
using Microsoft.Extensions.Options;

namespace Event.ControlPlane.Infrastructure.Coolify;

internal sealed class CoolifyResponseLimitHandler(IOptions<CoolifyOptions> options)
    : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken);
        if (!request.Options.TryGetValue(CoolifyRequestContext.Key, out _)
            || response.Content is null)
        {
            return response;
        }

        var maximumBytes = options.Value.MaximumResponseBytes;
        if (response.Content.Headers.ContentLength > maximumBytes)
        {
            response.Dispose();
            throw new CoolifyResponseTooLargeException();
        }

        try
        {
            var payload = await ReadBoundedAsync(response.Content, maximumBytes, cancellationToken);
            var replacement = new ByteArrayContent(payload);
            foreach (var header in response.Content.Headers)
            {
                if (!header.Key.Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
                {
                    replacement.Headers.TryAddWithoutValidation(header.Key, header.Value);
                }
            }

            response.Content.Dispose();
            response.Content = replacement;
            return response;
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    private static async Task<byte[]> ReadBoundedAsync(
        HttpContent content,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        await using var source = await content.ReadAsStreamAsync(cancellationToken);
        using var destination = new MemoryStream(Math.Min(maximumBytes, 16_384));
        var buffer = ArrayPool<byte>.Shared.Rent(8_192);
        try
        {
            while (true)
            {
                var read = await source.ReadAsync(buffer, cancellationToken);
                if (read == 0)
                {
                    return destination.ToArray();
                }

                if (destination.Length + read > maximumBytes)
                {
                    throw new CoolifyResponseTooLargeException();
                }

                await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }
    }
}

internal sealed class CoolifyResponseTooLargeException : Exception;
