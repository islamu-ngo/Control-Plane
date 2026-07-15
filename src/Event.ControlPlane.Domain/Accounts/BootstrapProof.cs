// ABOUTME: Models a hash-only subject-bound proof for one-time first-owner bootstrap.
// ABOUTME: Enforces the fixed ten-minute lifetime and irreversible consumption without plaintext.

using System.Security.Cryptography;
using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Accounts;

public enum BootstrapProofConsumptionResult
{
    Succeeded,
    Invalid,
    Expired,
    Consumed
}

public sealed class BootstrapProof
{
    public const int ProofHashLength = 32;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private byte[] _proofHash;

    private BootstrapProof()
    {
        _proofHash = [];
        Subject = null!;
    }

    private BootstrapProof(
        ReadOnlySpan<byte> proofHash,
        string subject,
        DateTimeOffset issuedAt,
        DateTimeOffset expiresAt)
    {
        if (proofHash.Length != ProofHashLength)
        {
            throw new ArgumentException("A SHA-256 bootstrap proof hash is required.", nameof(proofHash));
        }

        var issued = UtcTime.Require(issuedAt, nameof(issuedAt));
        ExpiresAt = UtcTime.Require(expiresAt, nameof(expiresAt));
        if (ExpiresAt - issued != Lifetime)
        {
            throw new ArgumentOutOfRangeException(nameof(expiresAt));
        }

        _proofHash = proofHash.ToArray();
        Subject = DomainGuard.Required(subject, 200, nameof(subject));
    }

    public byte[] ProofHash => (byte[])_proofHash.Clone();
    public string Subject { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? ConsumedAt { get; private set; }

    public static BootstrapProof CreateSha256(
        ReadOnlySpan<byte> proofHash,
        string subject,
        DateTimeOffset issuedAt,
        DateTimeOffset expiresAt) =>
        new(proofHash, subject, issuedAt, expiresAt);

    public BootstrapProofConsumptionResult TryConsume(
        ReadOnlySpan<byte> candidateHash,
        string subject,
        DateTimeOffset attemptedAt)
    {
        var timestamp = UtcTime.Require(attemptedAt, nameof(attemptedAt));
        Span<byte> normalizedCandidate = stackalloc byte[ProofHashLength];
        candidateHash[..Math.Min(candidateHash.Length, ProofHashLength)].CopyTo(normalizedCandidate);
        var matches = candidateHash.Length == ProofHashLength
            & CryptographicOperations.FixedTimeEquals(normalizedCandidate, _proofHash)
            & Subject.Equals(subject, StringComparison.Ordinal);
        if (!matches)
        {
            return BootstrapProofConsumptionResult.Invalid;
        }

        if (ConsumedAt is not null)
        {
            return BootstrapProofConsumptionResult.Consumed;
        }

        if (timestamp >= ExpiresAt)
        {
            return BootstrapProofConsumptionResult.Expired;
        }

        ConsumedAt = timestamp;
        return BootstrapProofConsumptionResult.Succeeded;
    }
}
