// ABOUTME: Defines the pending and lease-owned states of one credential file cleanup.
// ABOUTME: Supports expired-lease reclaim without adding terminal rows or secret-bearing history.

namespace Event.ControlPlane.Domain.Security;

public enum CredentialFileIntentStatus
{
    Pending,
    Claimed
}
