// ABOUTME: Defines the opaque reference returned for stored connector credentials.
// ABOUTME: Validates connector credential references before they cross Application boundaries.

namespace Event.ControlPlane.Application.Security;

public readonly record struct ConnectorCredentialReference
{
    public ConnectorCredentialReference(string value)
    {
        Value = RequireReference(value, nameof(value));
    }

    public string Value { get; }

    private static string RequireReference(string value, string parameterName)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrEmpty(normalized) || normalized.Length > 500)
        {
            throw new ArgumentException("A bounded opaque credential reference is required.", parameterName);
        }

        return normalized;
    }
}
