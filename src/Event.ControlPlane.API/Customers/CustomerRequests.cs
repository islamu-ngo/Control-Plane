// ABOUTME: Defines strict customer account request bodies for MVC model binding.
// ABOUTME: Rejects undeclared members while preserving revision and attribution payload shapes.

using System.Text.Json.Serialization;

namespace Event.ControlPlane.API.Customers;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreateCustomerAccountRequest
{
    public required string DisplayName { get; init; }
    public string? ExternalReference { get; init; }
    public string? CommercialAttributionReference { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateCustomerAccountRequest
{
    public required long ExpectedRevision { get; init; }
    public required string DisplayName { get; init; }
    public string? ExternalReference { get; init; }
    public string? CommercialAttributionReference { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CustomerLifecycleRequest
{
    public required long ExpectedRevision { get; init; }
}
