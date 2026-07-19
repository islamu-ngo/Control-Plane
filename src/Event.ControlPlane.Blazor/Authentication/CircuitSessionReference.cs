// ABOUTME: Identifies one Interactive Server circuit by opaque protected-ticket key and exact OIDC subject.
// ABOUTME: Rejects malformed references before they can reach the protected session store.

using Microsoft.AspNetCore.Authentication;

namespace Event.ControlPlane.Blazor.Authentication;

internal readonly record struct CircuitSessionReference(
    string SessionKey,
    string Subject,
    string CircuitId)
{
    internal bool IsValid =>
        ProtectedTicketStore.IsValidSessionKey(SessionKey, out _)
        && !string.IsNullOrWhiteSpace(Subject)
        && Subject.Length <= 200
        && !string.IsNullOrWhiteSpace(CircuitId)
        && CircuitId.Length <= 512;

    internal static bool TryCreate(
        AuthenticationTicket ticket,
        string circuitId,
        out CircuitSessionReference reference)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        var subject = ticket.Principal.FindFirst("sub")?.Value;
        reference = new CircuitSessionReference(
            ProtectedTicketStore.TryGetSessionKey(ticket, out var sessionKey) ? sessionKey : string.Empty,
            subject ?? string.Empty,
            circuitId);
        return ticket.Principal.Identity?.IsAuthenticated == true && reference.IsValid;
    }
}
