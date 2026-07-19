// ABOUTME: Defines the opaque reference for the currently active deployment bootstrap secret.
// ABOUTME: Prevents filesystem paths or secret material from crossing the Application boundary.

namespace Event.ControlPlane.Application.Security;

public readonly record struct DeploymentBootstrapCredentialReference
{
    private const string Prefix = "deployment-bootstrap:";

    public DeploymentBootstrapCredentialReference(string value)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrEmpty(normalized)
            || normalized.Length > 500
            || !normalized.StartsWith(Prefix, StringComparison.Ordinal)
            || !Guid.TryParseExact(normalized.AsSpan(Prefix.Length), "N", out var id)
            || id.Version != 7)
        {
            throw new ArgumentException(
                "A UUIDv7 deployment-bootstrap credential reference is required.",
                nameof(value));
        }

        Value = normalized;
    }

    public string Value { get; }
}
