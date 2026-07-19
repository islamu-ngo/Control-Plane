// ABOUTME: Models the single permanently closable Control Plane initialization state.
// ABOUTME: Records the first owning operator without exposing a runtime reopen transition.

using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Accounts;

public sealed class ControlPlaneInitialization
{
    public const int SingletonId = 1;
    public const string InitialDeploymentSecretCredentialReference =
        "deployment-bootstrap:0198683f3d4070008000000000000001";

    private ControlPlaneInitialization()
    {
    }

    public int Id { get; private set; }
    public bool IsClosed { get; private set; }
    public Guid? ClosedByOperatorAccountId { get; private set; }
    public string DeploymentSecretCredentialReference { get; private set; } = null!;
    public DateTimeOffset? ClosedAt { get; private set; }
    public long Revision { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static ControlPlaneInitialization CreateOpen(DateTimeOffset createdAt)
    {
        var timestamp = UtcTime.Require(createdAt, nameof(createdAt));
        return new ControlPlaneInitialization
        {
            Id = SingletonId,
            DeploymentSecretCredentialReference = InitialDeploymentSecretCredentialReference,
            Revision = 1,
            CreatedAt = timestamp,
            UpdatedAt = timestamp
        };
    }

    public void ReplaceDeploymentSecretCredentialReference(
        string credentialReference,
        DateTimeOffset changedAt)
    {
        if (IsClosed)
        {
            throw new InvalidOperationException("A closed Control Plane cannot rotate its deployment secret.");
        }

        var timestamp = UtcTime.Require(changedAt, nameof(changedAt));
        UtcTime.RequireNotBefore(timestamp, UpdatedAt, nameof(changedAt));
        var normalized = DomainGuard.Required(credentialReference, 500, nameof(credentialReference));
        const string prefix = "deployment-bootstrap:";
        if (!normalized.StartsWith(prefix, StringComparison.Ordinal)
            || !Guid.TryParseExact(normalized.AsSpan(prefix.Length), "N", out var id)
            || id.Version != 7)
        {
            throw new ArgumentException(
                "A UUIDv7 deployment-bootstrap credential reference is required.",
                nameof(credentialReference));
        }

        DeploymentSecretCredentialReference = normalized;
        UpdatedAt = timestamp;
        Revision = checked(Revision + 1);
    }

    public void Close(Guid operatorAccountId, DateTimeOffset changedAt)
    {
        if (IsClosed)
        {
            throw new InvalidOperationException("Control Plane initialization is already closed.");
        }

        var timestamp = UtcTime.Require(changedAt, nameof(changedAt));
        UtcTime.RequireNotBefore(timestamp, UpdatedAt, nameof(changedAt));
        ClosedByOperatorAccountId = DomainIdentity.RequireVersion7(
            operatorAccountId,
            nameof(operatorAccountId));
        IsClosed = true;
        ClosedAt = timestamp;
        UpdatedAt = timestamp;
        Revision = checked(Revision + 1);
    }
}
