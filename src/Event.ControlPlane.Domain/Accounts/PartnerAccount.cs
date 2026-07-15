// ABOUTME: Models the local partner boundary and its capacity-controlled lifecycle.
// ABOUTME: Keeps partner ownership explicit and excludes billing, pricing, and payment concepts.

using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Accounts;

public sealed class PartnerAccount
{
    private PartnerAccount(Guid id, string displayName, DateTimeOffset createdAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        DisplayName = DomainGuard.Required(displayName, 200, nameof(displayName));
        CreatedAt = UtcTime.Require(createdAt, nameof(createdAt));
        UpdatedAt = CreatedAt;
        Status = AccountStatus.Active;
        CapacityPolicy = ControlPlaneCapacityPolicy.Default();
        Revision = 1;
    }

    public Guid Id { get; }
    public string DisplayName { get; private set; }
    public AccountStatus Status { get; private set; }
    public ControlPlaneCapacityPolicy CapacityPolicy { get; private set; }
    public long Revision { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static PartnerAccount Create(Guid id, string displayName, DateTimeOffset createdAt) =>
        new(id, displayName, createdAt);

    public void Rename(string displayName, DateTimeOffset changedAt)
    {
        EnsureChangedAt(changedAt);
        DisplayName = DomainGuard.Required(displayName, 200, nameof(displayName));
        Revision = checked(Revision + 1);
        UpdatedAt = changedAt;
    }

    public void SetStatus(AccountStatus status, DateTimeOffset changedAt)
    {
        EnsureChangedAt(changedAt);
        Status = status;
        Revision = checked(Revision + 1);
        UpdatedAt = changedAt;
    }

    public void UpdateCapacityPolicy(ControlPlaneCapacityPolicy policy, DateTimeOffset changedAt)
    {
        ArgumentNullException.ThrowIfNull(policy);
        EnsureChangedAt(changedAt);
        if (Status != AccountStatus.Active)
        {
            throw new InvalidOperationException("Only an active partner can change capacity policy.");
        }

        CapacityPolicy = policy;
        Revision = checked(Revision + 1);
        UpdatedAt = changedAt;
    }

    private void EnsureChangedAt(DateTimeOffset changedAt) =>
        UtcTime.RequireNotBefore(changedAt, UpdatedAt, nameof(changedAt));
}
