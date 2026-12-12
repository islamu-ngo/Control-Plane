// ABOUTME: Defines the shared partner and customer account lifecycle states.
// ABOUTME: Keeps persisted account status names stable across both account aggregates.

namespace ControlPlane.Domain.Accounts;

public enum AccountStatus
{
    Active,
    Inactive
}
