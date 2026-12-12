// ABOUTME: Identifies the machine credential used to call a managed Event instance.
// ABOUTME: Couples the stable key identifier with its external credential reference.

using ControlPlane.Application.Security;

namespace ControlPlane.Application.Infrastructure;

public sealed record EventMachineCredential(
    string KeyId,
    MachineCredentialReference Reference);
