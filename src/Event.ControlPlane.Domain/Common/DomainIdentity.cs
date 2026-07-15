// ABOUTME: Centralizes UUIDv7 creation and aggregate identifier validation for the Domain layer.
// ABOUTME: Keeps identity invariants framework-free and reusable by every bounded context.

namespace Event.ControlPlane.Domain.Common;

public static class DomainIdentity
{
    public static Guid New() => Guid.CreateVersion7();

    public static Guid RequireVersion7(Guid value, string parameterName)
    {
        if (value == Guid.Empty || value.Version != 7)
        {
            throw new ArgumentException("Aggregate identifiers must be UUIDv7 values.", parameterName);
        }

        return value;
    }
}
