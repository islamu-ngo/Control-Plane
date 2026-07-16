// ABOUTME: Defines the strict JSON request bodies for support-grant creation and revocation.
// ABOUTME: Keeps transport binding separate from Application commands and rejects unmapped members.

using System.Text.Json.Serialization;
using Event.ControlPlane.Application.Features.Support;
using Event.ControlPlane.Domain.Support;

namespace Event.ControlPlane.API.Support;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreateSupportGrantRequest
{
    public required Guid CustomerAccountId { get; init; }
    public required Guid ManagedEventInstanceId { get; init; }
    public required string TicketReference { get; init; }
    public required string Reason { get; init; }
    public required SupportAccessMode AccessMode { get; init; }
    public required IReadOnlyList<SupportGrantAction> Actions { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }

    internal CreateSupportGrantCommand ToCommand() =>
        new(
            CustomerAccountId,
            ManagedEventInstanceId,
            TicketReference,
            Reason,
            AccessMode,
            Actions,
            ExpiresAt);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class RevokeSupportGrantRequest
{
    public required string Reason { get; init; }
}
