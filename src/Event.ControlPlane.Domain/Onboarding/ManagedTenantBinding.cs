// ABOUTME: Models the Control Plane reference to one Event-owned managed tenant outcome.
// ABOUTME: Preserves binding identity, freshness, availability, and explicit terminal revocation.

using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Onboarding;

public enum ManagedTenantBindingStatus
{
    Active,
    Unavailable,
    Revoked
}

public sealed class ManagedTenantBinding
{
    private ManagedTenantBinding()
    {
        TenantSlug = null!;
    }

    private ManagedTenantBinding(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid managedEventInstanceId,
        Guid eventTenantId,
        string tenantSlug,
        Guid provisioningOperationId,
        DateTimeOffset createdAt)
    {
        Id = DomainIdentity.RequireVersion7(id, nameof(id));
        PartnerAccountId = DomainIdentity.RequireVersion7(partnerAccountId, nameof(partnerAccountId));
        CustomerAccountId = DomainIdentity.RequireVersion7(customerAccountId, nameof(customerAccountId));
        ManagedEventInstanceId = DomainIdentity.RequireVersion7(
            managedEventInstanceId,
            nameof(managedEventInstanceId));
        EventTenantId = DomainIdentity.RequireVersion7(eventTenantId, nameof(eventTenantId));
        TenantSlug = DomainGuard.Required(tenantSlug, 100, nameof(tenantSlug));
        ProvisioningOperationId = DomainIdentity.RequireVersion7(
            provisioningOperationId,
            nameof(provisioningOperationId));
        CreatedAt = UtcTime.Require(createdAt, nameof(createdAt));
        LastObservedAt = CreatedAt;
        Status = ManagedTenantBindingStatus.Active;
    }

    public Guid Id { get; }
    public Guid PartnerAccountId { get; }
    public Guid CustomerAccountId { get; }
    public Guid ManagedEventInstanceId { get; }
    public Guid EventTenantId { get; }
    public string TenantSlug { get; }
    public Guid ProvisioningOperationId { get; }
    public ManagedTenantBindingStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset LastObservedAt { get; private set; }

    public static ManagedTenantBinding Create(
        Guid id,
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid managedEventInstanceId,
        Guid eventTenantId,
        string tenantSlug,
        Guid provisioningOperationId,
        DateTimeOffset createdAt) =>
        new(
            id,
            partnerAccountId,
            customerAccountId,
            managedEventInstanceId,
            eventTenantId,
            tenantSlug,
            provisioningOperationId,
            createdAt);

    public void RecordObservation(ManagedTenantBindingStatus status, DateTimeOffset observedAt)
    {
        if (!Enum.IsDefined(status))
        {
            throw new ArgumentOutOfRangeException(nameof(status));
        }

        if (Status == ManagedTenantBindingStatus.Revoked || status == ManagedTenantBindingStatus.Revoked)
        {
            throw new InvalidOperationException("Revocation is an explicit terminal transition.");
        }

        UtcTime.RequireNotBefore(observedAt, LastObservedAt, nameof(observedAt));
        Status = status;
        LastObservedAt = observedAt;
    }

    public void Revoke(DateTimeOffset revokedAt)
    {
        if (Status == ManagedTenantBindingStatus.Revoked)
        {
            throw new InvalidOperationException("The tenant binding is already revoked.");
        }

        UtcTime.RequireNotBefore(revokedAt, LastObservedAt, nameof(revokedAt));
        Status = ManagedTenantBindingStatus.Revoked;
        LastObservedAt = revokedAt;
    }
}
