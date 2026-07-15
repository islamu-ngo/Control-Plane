// ABOUTME: Exchanges bootstrap credentials only across the authenticated BFF-to-API boundary.
// ABOUTME: Retains the short-lived plaintext proof solely in the protected opaque session ticket.

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Event.ControlPlane.Blazor.Authentication;

namespace Event.ControlPlane.Blazor.Services;

internal enum BootstrapBffStatus
{
    Succeeded,
    MissingProof,
    Unauthorized,
    Rejected,
    Closed,
    Unavailable
}

internal sealed class BootstrapBffService(
    HttpClient client,
    ProtectedTicketStore ticketStore)
{
    private const int MaximumResponseBytes = 4 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    internal async Task<BootstrapBffStatus> IssueProofAsync(
        string sessionKey,
        string subject,
        ReadOnlyMemory<char> deploymentSecret,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/initialization/proof")
        {
            Content = JsonContent.Create(new IssueBootstrapProofRequest(deploymentSecret.ToString()))
        };
        using var response = await SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return MapFailure(response.StatusCode);
        }

        if (response.Content.Headers.ContentLength > MaximumResponseBytes)
        {
            return BootstrapBffStatus.Unavailable;
        }

        BootstrapProofResponse? payload;
        try
        {
            await response.Content.LoadIntoBufferAsync(MaximumResponseBytes, cancellationToken);
            payload = await response.Content.ReadFromJsonAsync<BootstrapProofResponse>(
                JsonOptions,
                cancellationToken);
        }
        catch (Exception exception) when (exception is JsonException or HttpRequestException)
        {
            return BootstrapBffStatus.Unavailable;
        }

        return payload is not null
            && await ticketStore.StoreBootstrapProofAsync(
                sessionKey,
                subject,
                payload.Proof,
                payload.ExpiresAt,
                cancellationToken)
                    ? BootstrapBffStatus.Succeeded
                    : BootstrapBffStatus.Unavailable;
    }

    internal async Task<BootstrapBffStatus> ClaimFirstOwnerAsync(
        string sessionKey,
        string subject,
        CancellationToken cancellationToken)
    {
        var proof = await ticketStore.GetBootstrapProofAsync(
            sessionKey,
            subject,
            cancellationToken);
        if (proof is null)
        {
            return BootstrapBffStatus.MissingProof;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "api/initialization/owner")
        {
            Content = JsonContent.Create(new ClaimFirstOwnerRequest(proof))
        };
        using var response = await SendAsync(request, cancellationToken);
        var status = response.IsSuccessStatusCode
            ? BootstrapBffStatus.Succeeded
            : MapFailure(response.StatusCode);
        if (response.IsSuccessStatusCode
            || response.StatusCode is HttpStatusCode.BadRequest
                or HttpStatusCode.Conflict
                or HttpStatusCode.Gone)
        {
            await ticketStore.ClearBootstrapProofAsync(sessionKey, cancellationToken);
        }

        return status;
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        try
        {
            return await client.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }
    }

    private static BootstrapBffStatus MapFailure(HttpStatusCode statusCode) => statusCode switch
    {
        HttpStatusCode.Unauthorized => BootstrapBffStatus.Unauthorized,
        HttpStatusCode.Forbidden => BootstrapBffStatus.Rejected,
        HttpStatusCode.Conflict or HttpStatusCode.Gone => BootstrapBffStatus.Closed,
        HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError => BootstrapBffStatus.Unavailable,
        _ => BootstrapBffStatus.Rejected
    };

    private sealed record IssueBootstrapProofRequest(string DeploymentSecret)
    {
        public override string ToString() => nameof(IssueBootstrapProofRequest);
    }

    private sealed record ClaimFirstOwnerRequest(string Proof)
    {
        public override string ToString() => nameof(ClaimFirstOwnerRequest);
    }

    private sealed record BootstrapProofResponse(string Proof, DateTimeOffset ExpiresAt);
}
