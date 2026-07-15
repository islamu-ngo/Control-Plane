// ABOUTME: Provides the aggregate-level check for at least one active Control Plane owner.
// ABOUTME: Keeps the last-owner invariant reusable without framework or persistence concerns.

namespace Event.ControlPlane.Domain.Accounts;

public static class OperatorAccounts
{
    public static bool HasAtLeastOneOwner(IEnumerable<OperatorAccount> accounts)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        return accounts.Any(account => account.Status == OperatorAccountStatus.Active && account.IsOwner);
    }
}
