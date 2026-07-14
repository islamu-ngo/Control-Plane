// ABOUTME: Models time-limited support authority for a real operator and explicit customer or instance scope.
// ABOUTME: Records ticket, reason, access mode, expiry, and revocation without any impersonation concept.

using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Support;

public enum SupportAccessMode
{
    ReadOnly,
    Reconcile
}

public enum SupportGrantAction
{
    ReadManagedInstance,
    ReadProvisioningOperation,
    ReconcileManagedInstanceStatus
}

public enum SupportGrantStatus
{
    Active,
    Revoked,
    Expired
}

public sealed class SupportGrant
{
    public static readonly TimeSpan MaximumLifetime = TimeSpan.FromHours(8);

    private SupportGrant()
    {
        ActorId = null!;
        TicketReference = null!;
        Reason = null!;
    }

    private SupportGrant(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid managedEventInstanceId,
        string actorId,
        string ticketReference,
        string reason,
        SupportAccessMode accessMode,
        IEnumerable<SupportGrantAction> actions,
        DateTimeOffset startsAt,
        DateTimeOffset expiresAt,
        DateTimeOffset createdAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        PartnerAccountId = DomainIdentity.RequireVersion7(partnerAccountId, nameof(partnerAccountId));
        CustomerAccountId = DomainIdentity.RequireVersion7(customerAccountId, nameof(customerAccountId));
        ManagedEventInstanceId = DomainIdentity.RequireVersion7(
            managedEventInstanceId,
            nameof(managedEventInstanceId));
        ActorId = DomainGuard.Required(actorId, 200, nameof(actorId));
        TicketReference = DomainGuard.Required(ticketReference, 200, nameof(ticketReference));
        Reason = DomainGuard.Required(reason, 1000, nameof(reason));
        AccessMode = accessMode;
        ActionMask = NormalizeActions(accessMode, actions);
        CreatedAt = UtcTime.Require(createdAt, nameof(createdAt));
        StartsAt = UtcTime.Require(startsAt, nameof(startsAt));
        ExpiresAt = UtcTime.Require(expiresAt, nameof(expiresAt));
        if (StartsAt < CreatedAt || ExpiresAt <= StartsAt || ExpiresAt - StartsAt > MaximumLifetime)
        {
            throw new ArgumentOutOfRangeException(nameof(expiresAt));
        }

        Status = SupportGrantStatus.Active;
    }

    public Guid Id { get; }
    public Guid PartnerAccountId { get; }
    public Guid CustomerAccountId { get; }
    public Guid ManagedEventInstanceId { get; }
    public string ActorId { get; }
    public string TicketReference { get; }
    public string Reason { get; }
    public SupportAccessMode AccessMode { get; }
    public int ActionMask { get; private set; }
    public IReadOnlyList<SupportGrantAction> Actions => Enum
        .GetValues<SupportGrantAction>()
        .Where(AllowsAction)
        .ToArray();
    public SupportGrantStatus Status { get; private set; }
    public DateTimeOffset StartsAt { get; }
    public DateTimeOffset ExpiresAt { get; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public DateTimeOffset? ExpiredAt { get; private set; }
    public string? RevokedByActorId { get; private set; }
    public string? RevocationReason { get; private set; }

    public static SupportGrant Create(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid managedEventInstanceId,
        string actorId,
        string ticketReference,
        string reason,
        SupportAccessMode accessMode,
        IEnumerable<SupportGrantAction> actions,
        DateTimeOffset startsAt,
        DateTimeOffset expiresAt,
        DateTimeOffset createdAt) =>
        new(
            id,
            partnerAccountId,
            customerAccountId,
            managedEventInstanceId,
            actorId,
            ticketReference,
            reason,
            accessMode,
            actions,
            startsAt,
            expiresAt,
            createdAt);

    public bool IsActiveAt(DateTimeOffset at)
    {
        UtcTime.Require(at, nameof(at));
        return Status == SupportGrantStatus.Active && at >= StartsAt && at < ExpiresAt;
    }

    public bool Allows(SupportGrantAction action, DateTimeOffset at) =>
        IsActiveAt(at) && AllowsAction(action);

    public void RecordExpiry(DateTimeOffset expiredAt)
    {
        if (Status != SupportGrantStatus.Active || expiredAt < ExpiresAt)
        {
            throw new InvalidOperationException("Only an elapsed active support grant can expire.");
        }

        ExpiredAt = UtcTime.Require(expiredAt, nameof(expiredAt));
        Status = SupportGrantStatus.Expired;
    }

    public void Revoke(string actorId, string reason, DateTimeOffset revokedAt)
    {
        if (Status == SupportGrantStatus.Revoked)
        {
            throw new InvalidOperationException("The support grant is already revoked.");
        }

        UtcTime.RequireNotBefore(revokedAt, CreatedAt, nameof(revokedAt));
        RevokedByActorId = DomainGuard.Required(actorId, 200, nameof(actorId));
        RevocationReason = DomainGuard.Required(reason, 1000, nameof(reason));
        RevokedAt = revokedAt;
        Status = SupportGrantStatus.Revoked;
    }

    private bool AllowsAction(SupportGrantAction action) =>
        Enum.IsDefined(action) && (ActionMask & Bit(action)) != 0;

    private static int NormalizeActions(
        SupportAccessMode accessMode,
        IEnumerable<SupportGrantAction> actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        var normalized = actions.Distinct().Order().ToArray();
        if (!Enum.IsDefined(accessMode)
            || normalized.Length is < 1 or > 3
            || normalized.Any(action => !Enum.IsDefined(action))
            || accessMode == SupportAccessMode.ReadOnly
                && normalized.Contains(SupportGrantAction.ReconcileManagedInstanceStatus))
        {
            throw new ArgumentException("The support action set is not allowed.", nameof(actions));
        }

        return normalized.Aggregate(0, (mask, action) => mask | Bit(action));
    }

    private static int Bit(SupportGrantAction action) => 1 << (int)action;
}
