// ABOUTME: Defines the bootstrap-proof persistence port for the Control Plane Application layer.
// ABOUTME: Keeps BootstrapProof entity access behind a capability-specific repository boundary.

using ControlPlane.Domain.Accounts;

namespace ControlPlane.Application.Persistence;

public interface IBootstrapProofRepository
{
    Task<BootstrapProof?> GetByHashForUpdateAsync(
        byte[] proofHash,
        CancellationToken cancellationToken);
    Task AddAsync(BootstrapProof proof, CancellationToken cancellationToken);
}
