// ABOUTME: Implements the IBootstrapProofRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class BootstrapProofRepository(ControlPlaneDbContext dbContext) :
    IBootstrapProofRepository
{
    async Task<BootstrapProof?> IBootstrapProofRepository.GetByHashForUpdateAsync(
        byte[] proofHash,
        CancellationToken cancellationToken)
    {
        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "Bootstrap proof locks require an active database transaction.");
        }

        return await dbContext.BootstrapProofs
            .FromSqlInterpolated(
                $"SELECT * FROM bootstrap_proofs WHERE proof_hash = {proofHash} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);
    }

    async Task IBootstrapProofRepository.AddAsync(
        BootstrapProof proof,
        CancellationToken cancellationToken) =>
        await dbContext.BootstrapProofs.AddAsync(proof, cancellationToken);

}
