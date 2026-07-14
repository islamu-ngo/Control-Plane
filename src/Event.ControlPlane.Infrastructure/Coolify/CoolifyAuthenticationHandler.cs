// ABOUTME: Adds a Coolify Bearer credential from callback-scoped protected storage per approved request.
// ABOUTME: Refuses cross-origin and non-API destinations and removes the header after transport completes.

using System.Net.Http.Headers;
using Event.ControlPlane.Application.Security;

namespace Event.ControlPlane.Infrastructure.Coolify;

internal sealed class CoolifyAuthenticationHandler(IConnectorCredentialStore credentialStore)
    : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        request.Headers.Authorization = null;
        if (!request.Options.TryGetValue(CoolifyRequestContext.Key, out var context))
        {
            return await base.SendAsync(request, cancellationToken);
        }

        if (!IsApprovedApiRequest(request.RequestUri, context.Origin))
        {
            throw new InvalidOperationException("Coolify authentication was blocked for an unapproved URI.");
        }

        var callbackStarted = false;
        try
        {
            return await credentialStore.UseAsync(
                context.CredentialReference,
                async (credential, callbackCancellationToken) =>
                {
                    callbackStarted = true;
                    try
                    {
                        request.Headers.Authorization = new AuthenticationHeaderValue(
                            "Bearer",
                            new string(credential.Span));
                        return await base.SendAsync(request, callbackCancellationToken);
                    }
                    catch (FormatException exception)
                    {
                        throw new CoolifyCredentialUnavailableException(exception);
                    }
                    finally
                    {
                        request.Headers.Authorization = null;
                    }
                },
                cancellationToken);
        }
        catch (Exception exception) when (
            !callbackStarted && IsCredentialStoreFailure(exception))
        {
            throw new CoolifyCredentialUnavailableException(exception);
        }
    }

    private static bool IsCredentialStoreFailure(Exception exception) =>
        exception is ArgumentException
            or IOException
            or KeyNotFoundException
            or System.Security.Cryptography.CryptographicException
            or UnauthorizedAccessException;

    private static bool IsApprovedApiRequest(Uri? requestUri, Uri origin) =>
        requestUri is { IsAbsoluteUri: true }
        && requestUri.GetLeftPart(UriPartial.Authority)
            .Equals(origin.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase)
        && (requestUri.AbsolutePath.Equals("/api/v1", StringComparison.Ordinal)
            || requestUri.AbsolutePath.StartsWith("/api/v1/", StringComparison.Ordinal));
}

internal sealed class CoolifyCredentialUnavailableException(Exception innerException)
    : Exception("The Coolify credential is unavailable.", innerException);
