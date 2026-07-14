// ABOUTME: Models partner-owned callback subscriptions and durable onboarding callback deliveries.
// ABOUTME: Keeps signing secrets opaque while bounding endpoints, payloads, claims, retries, and dead letters.

using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Domain.Common;
using Event.ControlPlane.Domain.Deployments;

namespace Event.ControlPlane.Domain.Onboarding;

public enum CallbackSubscriptionStatus
{
    Active,
    Revoked
}

public sealed class CallbackSubscription
{
    public const int MaximumEndpointLength = 2_048;

    private CallbackSubscription()
    {
        Endpoint = null!;
        SigningSecretReference = null!;
    }

    private CallbackSubscription(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        Uri endpoint,
        Guid signingKeyId,
        string signingSecretReference,
        DateTimeOffset createdAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        PartnerAccountId = DomainIdentity.RequireVersion7(partnerAccountId, nameof(partnerAccountId));
        CustomerAccountId = DomainIdentity.RequireVersion7(customerAccountId, nameof(customerAccountId));
        Endpoint = CallbackEndpointGuard.RequireSafeShape(endpoint, nameof(endpoint));
        SigningKeyId = DomainIdentity.RequireVersion7(signingKeyId, nameof(signingKeyId));
        SigningKeyVersion = 1;
        SigningSecretReference = DomainGuard.Required(
            signingSecretReference,
            500,
            nameof(signingSecretReference));
        Status = CallbackSubscriptionStatus.Active;
        CreatedAt = UtcTime.Require(createdAt, nameof(createdAt));
        UpdatedAt = CreatedAt;
    }

    public Guid Id { get; }
    public Guid PartnerAccountId { get; }
    public Guid CustomerAccountId { get; }
    public Uri Endpoint { get; }
    public CallbackSubscriptionStatus Status { get; private set; }
    public Guid SigningKeyId { get; private set; }
    public int SigningKeyVersion { get; private set; }
    public string SigningSecretReference { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? RotatedAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }

    public static CallbackSubscription Create(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        Uri endpoint,
        Guid signingKeyId,
        string signingSecretReference,
        DateTimeOffset createdAt) =>
        new(
            id,
            partnerAccountId,
            customerAccountId,
            endpoint,
            signingKeyId,
            signingSecretReference,
            createdAt);

    public string Rotate(
        Guid signingKeyId,
        string signingSecretReference,
        DateTimeOffset rotatedAt)
    {
        EnsureActive();
        UtcTime.RequireNotBefore(rotatedAt, UpdatedAt, nameof(rotatedAt));
        var previousReference = SigningSecretReference;
        SigningKeyId = DomainIdentity.RequireVersion7(signingKeyId, nameof(signingKeyId));
        SigningKeyVersion = checked(SigningKeyVersion + 1);
        SigningSecretReference = DomainGuard.Required(
            signingSecretReference,
            500,
            nameof(signingSecretReference));
        RotatedAt = rotatedAt;
        UpdatedAt = rotatedAt;
        return previousReference;
    }

    public string Revoke(DateTimeOffset revokedAt)
    {
        EnsureActive();
        UtcTime.RequireNotBefore(revokedAt, UpdatedAt, nameof(revokedAt));
        Status = CallbackSubscriptionStatus.Revoked;
        RevokedAt = revokedAt;
        UpdatedAt = revokedAt;
        return SigningSecretReference;
    }

    private void EnsureActive()
    {
        if (Status != CallbackSubscriptionStatus.Active)
        {
            throw new InvalidOperationException("The callback subscription is not active.");
        }
    }
}

public enum ClientOnboardingCallbackDeliveryStatus
{
    Pending,
    Processing,
    Failed,
    Delivered,
    DeadLettered
}

public sealed class ClientOnboardingCallbackDelivery
{
    public const int CurrentSchemaVersion = 1;
    public const int MaximumPayloadLength = 8_192;
    public const int MaximumFailureCodeLength = 100;
    public const int MaximumAttempts = 10;

    private ClientOnboardingCallbackDelivery()
    {
        EventType = null!;
        Payload = null!;
        PayloadHash = null!;
        CorrelationId = null!;
    }

    private ClientOnboardingCallbackDelivery(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid subscriptionId,
        Guid onboardingOrderId,
        Guid eventId,
        string eventType,
        ClientOnboardingOrderState state,
        string payload,
        string payloadHash,
        string correlationId,
        DateTimeOffset occurredAt,
        int maxAttempts)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        PartnerAccountId = DomainIdentity.RequireVersion7(partnerAccountId, nameof(partnerAccountId));
        CustomerAccountId = DomainIdentity.RequireVersion7(customerAccountId, nameof(customerAccountId));
        SubscriptionId = DomainIdentity.RequireVersion7(subscriptionId, nameof(subscriptionId));
        OnboardingOrderId = DomainIdentity.RequireVersion7(onboardingOrderId, nameof(onboardingOrderId));
        EventId = DomainIdentity.RequireVersion7(eventId, nameof(eventId));
        EventType = DomainGuard.Required(eventType, 100, nameof(eventType));
        if (!Enum.IsDefined(state))
        {
            throw new ArgumentOutOfRangeException(nameof(state));
        }

        State = state;
        Payload = DomainGuard.Required(payload, MaximumPayloadLength, nameof(payload));
        PayloadHash = DomainGuard.Sha256(payloadHash, nameof(payloadHash));
        var actualHash = SHA256.HashData(Encoding.UTF8.GetBytes(Payload));
        if (!CryptographicOperations.FixedTimeEquals(
                actualHash,
                Convert.FromHexString(PayloadHash)))
        {
            throw new ArgumentException("The callback payload hash does not match the payload.", nameof(payloadHash));
        }

        CorrelationId = DomainGuard.Required(correlationId, 200, nameof(correlationId));
        OccurredAt = UtcTime.Require(occurredAt, nameof(occurredAt));
        if (maxAttempts <= 0 || maxAttempts > MaximumAttempts)
        {
            throw new ArgumentOutOfRangeException(nameof(maxAttempts));
        }

        MaxAttempts = maxAttempts;
        Status = ClientOnboardingCallbackDeliveryStatus.Pending;
        CreatedAt = OccurredAt;
    }

    public Guid Id { get; }
    public Guid PartnerAccountId { get; }
    public Guid CustomerAccountId { get; }
    public Guid SubscriptionId { get; }
    public Guid OnboardingOrderId { get; }
    public Guid EventId { get; }
    public string EventType { get; }
    public ClientOnboardingOrderState State { get; }
    public int SchemaVersion => CurrentSchemaVersion;
    public string Payload { get; }
    public string PayloadHash { get; }
    public string CorrelationId { get; }
    public ClientOnboardingCallbackDeliveryStatus Status { get; private set; }
    public int AttemptCount { get; private set; }
    public int MaxAttempts { get; }
    public string? FailureCode { get; private set; }
    public string? ClaimOwner { get; private set; }
    public DateTimeOffset? ClaimExpiresAt { get; private set; }
    public DateTimeOffset OccurredAt { get; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset? LastAttemptAt { get; private set; }
    public DateTimeOffset? NextAttemptAt { get; private set; }
    public DateTimeOffset? DeliveredAt { get; private set; }
    public DateTimeOffset? DeadLetteredAt { get; private set; }
    public Guid? LastSigningKeyId { get; private set; }
    public int? LastSigningKeyVersion { get; private set; }

    public static ClientOnboardingCallbackDelivery Create(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid subscriptionId,
        Guid onboardingOrderId,
        Guid eventId,
        string eventType,
        ClientOnboardingOrderState state,
        string payload,
        string payloadHash,
        string correlationId,
        DateTimeOffset occurredAt,
        int maxAttempts) =>
        new(
            id,
            partnerAccountId,
            customerAccountId,
            subscriptionId,
            onboardingOrderId,
            eventId,
            eventType,
            state,
            payload,
            payloadHash,
            correlationId,
            occurredAt,
            maxAttempts);

    public bool TryClaim(string claimOwner, DateTimeOffset claimedAt, TimeSpan leaseDuration)
    {
        var owner = DomainGuard.Required(claimOwner, 200, nameof(claimOwner));
        UtcTime.RequireNotBefore(claimedAt, CreatedAt, nameof(claimedAt));
        if (leaseDuration <= TimeSpan.Zero || leaseDuration > TimeSpan.FromMinutes(10))
        {
            throw new ArgumentOutOfRangeException(nameof(leaseDuration));
        }

        var canClaim = Status == ClientOnboardingCallbackDeliveryStatus.Pending
            || Status == ClientOnboardingCallbackDeliveryStatus.Failed
                && (NextAttemptAt is null || NextAttemptAt <= claimedAt)
            || Status == ClientOnboardingCallbackDeliveryStatus.Processing
                && ClaimExpiresAt <= claimedAt;
        if (!canClaim)
        {
            return false;
        }

        Status = ClientOnboardingCallbackDeliveryStatus.Processing;
        ClaimOwner = owner;
        ClaimExpiresAt = claimedAt.Add(leaseDuration);
        return true;
    }

    public bool TryBeginAttempt(string claimOwner, DateTimeOffset attemptedAt)
    {
        EnsureClaimOwner(claimOwner, attemptedAt);
        if (AttemptCount >= MaxAttempts)
        {
            return false;
        }

        LastAttemptAt = attemptedAt;
        AttemptCount = checked(AttemptCount + 1);
        return true;
    }

    public void MarkDelivered(
        string claimOwner,
        Guid signingKeyId,
        int signingKeyVersion,
        DateTimeOffset deliveredAt)
    {
        EnsureClaimOwner(claimOwner, deliveredAt);
        SetSigningKey(signingKeyId, signingKeyVersion);
        Status = ClientOnboardingCallbackDeliveryStatus.Delivered;
        FailureCode = null;
        ClaimOwner = null;
        ClaimExpiresAt = null;
        NextAttemptAt = null;
        DeliveredAt = deliveredAt;
    }

    public void MarkFailed(
        string claimOwner,
        Guid signingKeyId,
        int signingKeyVersion,
        string failureCode,
        DateTimeOffset failedAt,
        int initialRetryDelaySeconds,
        int maximumRetryDelaySeconds)
    {
        EnsureClaimOwner(claimOwner, failedAt);
        SetSigningKey(signingKeyId, signingKeyVersion);
        ValidateRetryDelays(initialRetryDelaySeconds, maximumRetryDelaySeconds);
        FailureCode = DomainGuard.Required(
            failureCode,
            MaximumFailureCodeLength,
            nameof(failureCode));
        ClaimOwner = null;
        ClaimExpiresAt = null;
        if (AttemptCount >= MaxAttempts)
        {
            Status = ClientOnboardingCallbackDeliveryStatus.DeadLettered;
            NextAttemptAt = null;
            DeadLetteredAt = failedAt;
            return;
        }

        Status = ClientOnboardingCallbackDeliveryStatus.Failed;
        var exponent = Math.Min(AttemptCount - 1, 30);
        var delay = Math.Min(
            (long)initialRetryDelaySeconds << exponent,
            maximumRetryDelaySeconds);
        NextAttemptAt = failedAt.AddSeconds(delay);
    }

    public void MarkDeadLettered(
        string claimOwner,
        string failureCode,
        DateTimeOffset deadLetteredAt)
    {
        EnsureClaimOwner(claimOwner, deadLetteredAt);
        FailureCode = DomainGuard.Required(
            failureCode,
            MaximumFailureCodeLength,
            nameof(failureCode));
        Status = ClientOnboardingCallbackDeliveryStatus.DeadLettered;
        ClaimOwner = null;
        ClaimExpiresAt = null;
        NextAttemptAt = null;
        DeadLetteredAt = deadLetteredAt;
    }

    private void EnsureClaimOwner(string claimOwner, DateTimeOffset changedAt)
    {
        UtcTime.RequireNotBefore(changedAt, LastAttemptAt ?? CreatedAt, nameof(changedAt));
        if (Status != ClientOnboardingCallbackDeliveryStatus.Processing
            || !string.Equals(ClaimOwner, claimOwner, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The callback delivery claim is not owned by this worker.");
        }
    }

    private void SetSigningKey(Guid signingKeyId, int signingKeyVersion)
    {
        LastSigningKeyId = DomainIdentity.RequireVersion7(signingKeyId, nameof(signingKeyId));
        if (signingKeyVersion <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(signingKeyVersion));
        }

        LastSigningKeyVersion = signingKeyVersion;
    }

    private static void ValidateRetryDelays(
        int initialRetryDelaySeconds,
        int maximumRetryDelaySeconds)
    {
        if (initialRetryDelaySeconds <= 0
            || maximumRetryDelaySeconds < initialRetryDelaySeconds
            || maximumRetryDelaySeconds > 86_400)
        {
            throw new ArgumentOutOfRangeException(nameof(initialRetryDelaySeconds));
        }
    }
}

public static class CallbackEndpointGuard
{
    private static readonly (uint Network, uint Mask)[] NonGlobalIpv4Ranges =
    [
        (0x00000000u, 0xFF000000u), // 0.0.0.0/8
        (0x0A000000u, 0xFF000000u), // 10.0.0.0/8
        (0x64400000u, 0xFFC00000u), // 100.64.0.0/10
        (0x7F000000u, 0xFF000000u), // 127.0.0.0/8
        (0xA9FE0000u, 0xFFFF0000u), // 169.254.0.0/16
        (0xAC100000u, 0xFFF00000u), // 172.16.0.0/12
        (0xC0000000u, 0xFFFFFF00u), // 192.0.0.0/24
        (0xC0000200u, 0xFFFFFF00u), // 192.0.2.0/24
        (0xC0586300u, 0xFFFFFF00u), // 192.88.99.0/24
        (0xC0A80000u, 0xFFFF0000u), // 192.168.0.0/16
        (0xC6120000u, 0xFFFE0000u), // 198.18.0.0/15
        (0xC6336400u, 0xFFFFFF00u), // 198.51.100.0/24
        (0xCB007100u, 0xFFFFFF00u), // 203.0.113.0/24
        (0xE0000000u, 0xF0000000u), // 224.0.0.0/4
        (0xF0000000u, 0xF0000000u)  // 240.0.0.0/4
    ];
    private static readonly byte[] IetfProtocolAssignments = Ipv6("2001::");
    private static readonly byte[] WellKnownNat64 = Ipv6("64:ff9b::");
    private static readonly (byte[] Network, int PrefixLength)[] GlobalIetfProtocolRanges =
    [
        (Ipv6("2001:1::1"), 128),
        (Ipv6("2001:1::2"), 128),
        (Ipv6("2001:1::3"), 128),
        (Ipv6("2001:3::"), 32),
        (Ipv6("2001:4:112::"), 48),
        (Ipv6("2001:20::"), 28),
        (Ipv6("2001:30::"), 28)
    ];
    private static readonly (byte[] Network, int PrefixLength)[] AllocatedGlobalIpv6Ranges =
    [
        (Ipv6("2001:200::"), 23),
        (Ipv6("2001:400::"), 23),
        (Ipv6("2001:600::"), 23),
        (Ipv6("2001:800::"), 22),
        (Ipv6("2001:c00::"), 23),
        (Ipv6("2001:e00::"), 23),
        (Ipv6("2001:1200::"), 23),
        (Ipv6("2001:1400::"), 22),
        (Ipv6("2001:1800::"), 23),
        (Ipv6("2001:1a00::"), 23),
        (Ipv6("2001:1c00::"), 22),
        (Ipv6("2001:2000::"), 19),
        (Ipv6("2001:4000::"), 23),
        (Ipv6("2001:4200::"), 23),
        (Ipv6("2001:4400::"), 23),
        (Ipv6("2001:4600::"), 23),
        (Ipv6("2001:4800::"), 23),
        (Ipv6("2001:4a00::"), 23),
        (Ipv6("2001:4c00::"), 23),
        (Ipv6("2001:5000::"), 20),
        (Ipv6("2001:8000::"), 19),
        (Ipv6("2001:a000::"), 20),
        (Ipv6("2001:b000::"), 20),
        (Ipv6("2003::"), 18),
        (Ipv6("2400::"), 12),
        (Ipv6("2410::"), 12),
        (Ipv6("2600::"), 12),
        (Ipv6("2610::"), 23),
        (Ipv6("2620::"), 23),
        (Ipv6("2630::"), 12),
        (Ipv6("2800::"), 12),
        (Ipv6("2a00::"), 12),
        (Ipv6("2a10::"), 12),
        (Ipv6("2c00::"), 12)
    ];
    private static readonly (byte[] Network, int PrefixLength)[] NonGlobalIpv6Ranges =
    [
        (Ipv6("2001:db8::"), 32),
        (Ipv6("2002::"), 16),
        (Ipv6("3f00::"), 8)
    ];

    public static Uri RequireSafeShape(Uri endpoint, string parameterName)
    {
        var value = SpecificationGuard.HttpsEndpoint(endpoint, false, parameterName);
        if (value.AbsoluteUri.Length > CallbackSubscription.MaximumEndpointLength
            || string.Equals(value.Host, "localhost", StringComparison.OrdinalIgnoreCase)
            || value.Host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
            || value.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
            || value.Host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase)
            || IPAddress.TryParse(value.Host, out var address) && !IsPublicAddress(address))
        {
            throw new ArgumentException("A public bounded HTTPS callback endpoint is required.", parameterName);
        }

        return value;
    }

    public static bool IsPublicAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address)
            || address.Equals(IPAddress.Any)
            || address.Equals(IPAddress.IPv6Any)
            || address.Equals(IPAddress.None)
            || address.Equals(IPAddress.IPv6None))
        {
            return false;
        }

        var bytes = address.GetAddressBytes();
        if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
        {
            var value = BinaryPrimitives.ReadUInt32BigEndian(bytes);
            return !NonGlobalIpv4Ranges.Any(range => (value & range.Mask) == range.Network);
        }

        if (IsInIpv6Prefix(bytes, WellKnownNat64, 96))
        {
            return IsPublicAddress(new IPAddress(bytes.AsSpan(12, 4)));
        }

        if (IsInIpv6Prefix(bytes, IetfProtocolAssignments, 23))
        {
            return GlobalIetfProtocolRanges.Any(range =>
                IsInIpv6Prefix(bytes, range.Network, range.PrefixLength));
        }

        return !NonGlobalIpv6Ranges.Any(range =>
                IsInIpv6Prefix(bytes, range.Network, range.PrefixLength))
            && AllocatedGlobalIpv6Ranges.Any(range =>
                IsInIpv6Prefix(bytes, range.Network, range.PrefixLength));
    }

    private static bool IsInIpv6Prefix(
        ReadOnlySpan<byte> address,
        ReadOnlySpan<byte> network,
        int prefixLength)
    {
        var completeBytes = prefixLength / 8;
        if (!address[..completeBytes].SequenceEqual(network[..completeBytes]))
        {
            return false;
        }

        var remainingBits = prefixLength % 8;
        if (remainingBits == 0)
        {
            return true;
        }

        var mask = (byte)(0xFF << (8 - remainingBits));
        return (address[completeBytes] & mask) == (network[completeBytes] & mask);
    }

    private static byte[] Ipv6(string value) => IPAddress.Parse(value).GetAddressBytes();
}
