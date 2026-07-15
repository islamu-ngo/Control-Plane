// ABOUTME: Models directional machine credential metadata without storing credential material.
// ABOUTME: Preserves bounded references, fingerprints, scopes, rotation version, expiry, and revocation state.

using System.Collections.ObjectModel;
using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Registration;

public enum MachineCredentialDirection
{
    EventToControlPlane,
    ControlPlaneToEvent
}

public enum MachineCredentialStatus
{
    Active,
    Revoked
}

public sealed class MachineCredentialMetadata
{
    private MachineCredentialMetadata()
    {
        KeyId = null!;
        CredentialReference = null!;
        Fingerprint = null!;
        Scopes = Array.AsReadOnly(Array.Empty<string>());
    }

    private MachineCredentialMetadata(
        Guid id,
        Guid managedEventInstanceId,
        MachineCredentialDirection direction,
        string keyId,
        string credentialReference,
        string fingerprint,
        IEnumerable<string> scopes,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        ManagedEventInstanceId = DomainIdentity.RequireVersion7(
            managedEventInstanceId,
            nameof(managedEventInstanceId));
        Direction = direction;
        KeyId = DomainGuard.Required(keyId, 64, nameof(keyId));
        CredentialReference = DomainGuard.Required(credentialReference, 500, nameof(credentialReference));
        Fingerprint = DomainGuard.Required(fingerprint, 200, nameof(fingerprint));
        Scopes = DomainGuard.Scopes(scopes, nameof(scopes));
        CreatedAt = UtcTime.Require(createdAt, nameof(createdAt));
        UpdatedAt = CreatedAt;
        ExpiresAt = UtcTime.Require(expiresAt, nameof(expiresAt));
        if (ExpiresAt <= CreatedAt)
        {
            throw new ArgumentOutOfRangeException(nameof(expiresAt));
        }

        Version = 1;
        Status = MachineCredentialStatus.Active;
    }

    public Guid Id { get; }
    public Guid ManagedEventInstanceId { get; }
    public MachineCredentialDirection Direction { get; }
    public string KeyId { get; }
    public string CredentialReference { get; private set; }
    public string Fingerprint { get; private set; }
    public ReadOnlyCollection<string> Scopes { get; private set; }
    public int Version { get; private set; }
    public MachineCredentialStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }

    public static MachineCredentialMetadata Create(
        Guid id,
        Guid managedEventInstanceId,
        MachineCredentialDirection direction,
        string keyId,
        string credentialReference,
        string fingerprint,
        IEnumerable<string> scopes,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt) =>
        new(
            id,
            managedEventInstanceId,
            direction,
            keyId,
            credentialReference,
            fingerprint,
            scopes,
            createdAt,
            expiresAt);

    public bool IsActiveAt(DateTimeOffset at)
    {
        UtcTime.Require(at, nameof(at));
        return Status == MachineCredentialStatus.Active && at < ExpiresAt;
    }

    public void Rotate(
        string credentialReference,
        string fingerprint,
        IEnumerable<string> scopes,
        DateTimeOffset rotatedAt,
        DateTimeOffset expiresAt)
    {
        EnsureNotRevoked();
        UtcTime.RequireNotBefore(rotatedAt, UpdatedAt, nameof(rotatedAt));
        var normalizedExpiry = UtcTime.Require(expiresAt, nameof(expiresAt));
        if (normalizedExpiry <= rotatedAt)
        {
            throw new ArgumentOutOfRangeException(nameof(expiresAt));
        }

        CredentialReference = DomainGuard.Required(credentialReference, 500, nameof(credentialReference));
        Fingerprint = DomainGuard.Required(fingerprint, 200, nameof(fingerprint));
        Scopes = DomainGuard.Scopes(scopes, nameof(scopes));
        Version = checked(Version + 1);
        UpdatedAt = rotatedAt;
        ExpiresAt = normalizedExpiry;
    }

    public void Revoke(DateTimeOffset revokedAt)
    {
        EnsureNotRevoked();
        UtcTime.RequireNotBefore(revokedAt, UpdatedAt, nameof(revokedAt));
        Status = MachineCredentialStatus.Revoked;
        RevokedAt = revokedAt;
        UpdatedAt = revokedAt;
    }

    private void EnsureNotRevoked()
    {
        if (Status == MachineCredentialStatus.Revoked)
        {
            throw new InvalidOperationException("A revoked credential cannot be changed.");
        }
    }
}
