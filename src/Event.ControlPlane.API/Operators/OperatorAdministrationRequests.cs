// ABOUTME: Defines the strict JSON bodies accepted by operator lifecycle MVC actions.
// ABOUTME: Rejects unmapped properties while preserving revision and fixed-role payload shapes.

using System.Text.Json.Serialization;
using Event.ControlPlane.Domain.Accounts;

namespace Event.ControlPlane.API.Operators;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ActivateOperatorRequest
{
    public required long ExpectedRevision { get; init; }
    public required IReadOnlyList<OperatorRole> Roles { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class OperatorRevisionRequest
{
    public required long ExpectedRevision { get; init; }
}
