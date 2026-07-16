// ABOUTME: Defines the secret-safe initialization request and response transport contracts.
// ABOUTME: Prevents bootstrap credentials from appearing in string representations or logs.

namespace Event.ControlPlane.API.Initialization;

public sealed record IssueBootstrapProofRequest(string? DeploymentSecret)
{
    public override string ToString() => nameof(IssueBootstrapProofRequest);
}

public sealed record ClaimFirstOwnerRequest(string? Proof)
{
    public override string ToString() => nameof(ClaimFirstOwnerRequest);
}

public sealed record RotateBootstrapSecretRequest(string? CurrentSecret, string? ReplacementSecret)
{
    public override string ToString() => nameof(RotateBootstrapSecretRequest);
}

public sealed record BootstrapProofResponse(string Proof, DateTimeOffset ExpiresAt);

public sealed record BootstrapClaimResponse(Guid OperatorAccountId, bool AlreadyClaimed);
