// ABOUTME: Represents a Coolify infrastructure connection using only server-side credential references.
// ABOUTME: Tracks enablement, validation, and bounded capability evidence without storing plaintext secrets.

using System.Collections.ObjectModel;
using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Infrastructure;

public enum InfrastructureConnectionStatus
{
    Enabled,
    Disabled,
    Revoked
}

public enum CoolifyTokenPermission
{
    Read,
    ReadSensitive,
    Write,
    Deploy
}

public sealed class InfrastructureConnection
{
    private InfrastructureConnection(
        Guid id,
        Guid partnerAccountId,
        Uri endpoint,
        string teamReference,
        string credentialReference,
        DateTimeOffset createdAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        PartnerAccountId = DomainIdentity.RequireVersion7(partnerAccountId, nameof(partnerAccountId));
        Endpoint = DomainGuard.AbsoluteHttpUri(endpoint, nameof(endpoint));
        TeamReference = DomainGuard.Required(teamReference, 200, nameof(teamReference));
        CredentialReference = DomainGuard.Required(credentialReference, 500, nameof(credentialReference));
        CreatedAt = UtcTime.Require(createdAt, nameof(createdAt));
        UpdatedAt = CreatedAt;
        Status = InfrastructureConnectionStatus.Enabled;
        DeclaredTokenPermissions = Array.AsReadOnly(Array.Empty<CoolifyTokenPermission>());
        Capabilities = Array.AsReadOnly(Array.Empty<string>());
    }

    public Guid Id { get; }
    public Guid PartnerAccountId { get; }
    public Uri Endpoint { get; private set; }
    public string TeamReference { get; private set; }
    public string? CredentialReference { get; private set; }
    public InfrastructureConnectionStatus Status { get; private set; }
    public DateTimeOffset? LastValidatedAt { get; private set; }
    public DateTimeOffset? LastSuccessfulValidationAt { get; private set; }
    public bool? LastValidationSucceeded { get; private set; }
    public string? LastValidationErrorCode { get; private set; }
    public string? ProviderVersion { get; private set; }
    public int? CapabilitySnapshotVersion { get; private set; }
    public DateTimeOffset? CapabilitySnapshotObservedAt { get; private set; }
    public ReadOnlyCollection<CoolifyTokenPermission> DeclaredTokenPermissions { get; private set; }
    public ReadOnlyCollection<string> Capabilities { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static InfrastructureConnection CreateCoolify(
        Guid id,
        Guid partnerAccountId,
        Uri endpoint,
        string teamReference,
        string credentialReference,
        IEnumerable<CoolifyTokenPermission> declaredTokenPermissions,
        DateTimeOffset createdAt) =>
        Create(
            id,
            partnerAccountId,
            endpoint,
            teamReference,
            credentialReference,
            declaredTokenPermissions,
            createdAt);

    private static InfrastructureConnection Create(
        Guid id,
        Guid partnerAccountId,
        Uri endpoint,
        string teamReference,
        string credentialReference,
        IEnumerable<CoolifyTokenPermission> declaredTokenPermissions,
        DateTimeOffset createdAt)
    {
        var connection = new InfrastructureConnection(
            id,
            partnerAccountId,
            endpoint,
            teamReference,
            credentialReference,
            createdAt);
        connection.DeclaredTokenPermissions = NormalizePermissions(declaredTokenPermissions);
        return connection;
    }

    public void UpdateConnection(
        Uri endpoint,
        string teamReference,
        DateTimeOffset changedAt)
    {
        EnsureNotRevoked();
        EnsureChangedAt(changedAt);
        var normalizedEndpoint = DomainGuard.AbsoluteHttpUri(endpoint, nameof(endpoint));
        var normalizedTeamReference = DomainGuard.Required(teamReference, 200, nameof(teamReference));

        Endpoint = normalizedEndpoint;
        TeamReference = normalizedTeamReference;
        UpdatedAt = changedAt;
    }

    public void ReplaceCredentialReference(string credentialReference, DateTimeOffset changedAt)
    {
        EnsureEnabled();
        EnsureChangedAt(changedAt);
        CredentialReference = DomainGuard.Required(credentialReference, 500, nameof(credentialReference));
        UpdatedAt = changedAt;
    }

    public void ReplaceDeclaredTokenPermissions(
        IEnumerable<CoolifyTokenPermission> declaredTokenPermissions,
        DateTimeOffset changedAt)
    {
        EnsureEnabled();
        EnsureChangedAt(changedAt);
        DeclaredTokenPermissions = NormalizePermissions(declaredTokenPermissions);
        UpdatedAt = changedAt;
    }

    public void RecordSuccessfulValidation(
        string providerVersion,
        int capabilitySnapshotVersion,
        IEnumerable<string> capabilities,
        DateTimeOffset validatedAt)
    {
        EnsureEnabled();
        EnsureChangedAt(validatedAt);
        var normalizedCapabilities = DomainGuard.BoundedStringSet(capabilities, nameof(capabilities));
        if (capabilitySnapshotVersion <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capabilitySnapshotVersion));
        }

        LastValidatedAt = validatedAt;
        LastSuccessfulValidationAt = validatedAt;
        LastValidationSucceeded = true;
        LastValidationErrorCode = null;
        ProviderVersion = DomainGuard.Required(providerVersion, 100, nameof(providerVersion));
        CapabilitySnapshotVersion = capabilitySnapshotVersion;
        CapabilitySnapshotObservedAt = validatedAt;
        Capabilities = normalizedCapabilities;
        UpdatedAt = validatedAt;
    }

    public void RecordFailedValidation(string redactedErrorCode, DateTimeOffset validatedAt)
    {
        EnsureEnabled();
        EnsureChangedAt(validatedAt);
        var normalizedErrorCode = DomainGuard.Required(
            redactedErrorCode,
            100,
            nameof(redactedErrorCode));

        LastValidatedAt = validatedAt;
        LastValidationSucceeded = false;
        LastValidationErrorCode = normalizedErrorCode;
        UpdatedAt = validatedAt;
    }

    public void SetEnabled(bool enabled, DateTimeOffset changedAt)
    {
        EnsureNotRevoked();
        EnsureChangedAt(changedAt);
        Status = enabled
            ? InfrastructureConnectionStatus.Enabled
            : InfrastructureConnectionStatus.Disabled;
        UpdatedAt = changedAt;
    }

    public void Revoke(DateTimeOffset revokedAt)
    {
        EnsureNotRevoked();
        EnsureChangedAt(revokedAt);
        Status = InfrastructureConnectionStatus.Revoked;
        CredentialReference = null;
        UpdatedAt = revokedAt;
    }

    public string RequireCredentialReference() =>
        CredentialReference
        ?? throw new InvalidOperationException("The infrastructure connection has no active credential.");

    private void EnsureEnabled()
    {
        if (Status != InfrastructureConnectionStatus.Enabled)
        {
            throw new InvalidOperationException("The infrastructure connection must be enabled.");
        }
    }

    private void EnsureNotRevoked()
    {
        if (Status == InfrastructureConnectionStatus.Revoked)
        {
            throw new InvalidOperationException("A revoked infrastructure connection cannot be changed.");
        }
    }

    private void EnsureChangedAt(DateTimeOffset changedAt) =>
        UtcTime.RequireNotBefore(changedAt, UpdatedAt, nameof(changedAt));

    private static ReadOnlyCollection<CoolifyTokenPermission> NormalizePermissions(
        IEnumerable<CoolifyTokenPermission> permissions)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        var normalized = permissions.Distinct().Order().ToArray();
        if (normalized.Length == 0
            || normalized.Any(permission => !Enum.IsDefined(permission))
            || !normalized.Contains(CoolifyTokenPermission.Read))
        {
            throw new ArgumentException(
                "A Coolify token permission profile must include read permission.",
                nameof(permissions));
        }

        return Array.AsReadOnly(normalized);
    }
}
