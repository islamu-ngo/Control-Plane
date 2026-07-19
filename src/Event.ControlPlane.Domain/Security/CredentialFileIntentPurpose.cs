// ABOUTME: Distinguishes a bindable staged file from an irreversible deletion request.
// ABOUTME: Prevents cleanup workers from deleting credentials that a live request can still bind.

namespace Event.ControlPlane.Domain.Security;

public enum CredentialFileIntentPurpose
{
    Staged,
    Delete
}
