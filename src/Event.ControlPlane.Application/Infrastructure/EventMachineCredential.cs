// ABOUTME: Identifies the machine credential used to call a managed Event instance.
// ABOUTME: Couples the stable key identifier with its external credential reference.

using Event.ControlPlane.Application.Security;

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record EventMachineCredential(
    string KeyId,
    MachineCredentialReference Reference);
