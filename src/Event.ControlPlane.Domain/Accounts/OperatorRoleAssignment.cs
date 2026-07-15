// ABOUTME: Models one typed role assignment owned by an operator account.
// ABOUTME: Preserves assignment identity and UTC timestamp invariants for persistence.

using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Accounts;

public sealed class OperatorRoleAssignment
{
    private OperatorRoleAssignment()
    {
    }

    public Guid OperatorAccountId { get; private set; }
    public OperatorRole Role { get; private set; }
    public DateTimeOffset AssignedAt { get; private set; }

    internal static OperatorRoleAssignment Create(
        Guid operatorAccountId,
        OperatorRole role,
        DateTimeOffset assignedAt)
    {
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentException("An approved operator role is required.", nameof(role));
        }

        return new OperatorRoleAssignment
        {
            OperatorAccountId = DomainIdentity.RequireVersion7(operatorAccountId, nameof(operatorAccountId)),
            Role = role,
            AssignedAt = UtcTime.Require(assignedAt, nameof(assignedAt))
        };
    }
}
