// ABOUTME: Defines the pending, active, and disabled operator account lifecycle.
// ABOUTME: Keeps persisted operator status names stable outside the aggregate implementation.

namespace Event.ControlPlane.Domain.Accounts;

public enum OperatorAccountStatus
{
    Pending,
    Active,
    Disabled
}
