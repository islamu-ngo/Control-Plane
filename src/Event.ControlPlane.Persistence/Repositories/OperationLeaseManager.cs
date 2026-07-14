// ABOUTME: Claims and renews provisioning-operation leases through aggregate methods and EF concurrency.
// ABOUTME: Returns false/null on lost races instead of leaking provider-specific concurrency exceptions.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Operations;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class OperationLeaseManager(ControlPlaneDbContext dbContext) : IOperationLeaseManager
{
    public async Task<ProvisioningOperation?> TryClaimNextAsync(
        string leaseOwner,
        DateTimeOffset claimedAt,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken)
    {
        var operation = await dbContext.ProvisioningOperations
            .Include(entity => entity.Attempts)
            .Where(entity =>
                (entity.Status == ProvisioningOperationStatus.Pending
                    || entity.Status == ProvisioningOperationStatus.Running)
                && (entity.NextAttemptAt == null || entity.NextAttemptAt <= claimedAt)
                && (entity.LeaseExpiresAt == null || entity.LeaseExpiresAt <= claimedAt))
            .OrderBy(entity => entity.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (operation is null)
        {
            return null;
        }

        operation.AcquireLease(leaseOwner, claimedAt, leaseDuration);
        return await SaveRaceAsync(operation, cancellationToken);
    }

    public async Task<bool> HeartbeatAsync(
        Guid operationId,
        string leaseOwner,
        DateTimeOffset heartbeatAt,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken)
    {
        var operation = await dbContext.ProvisioningOperations
            .SingleOrDefaultAsync(
                entity => entity.Id == operationId
                    && entity.LeaseOwner == leaseOwner
                    && entity.LeaseExpiresAt > heartbeatAt,
                cancellationToken);

        if (operation is null)
        {
            return false;
        }

        operation.RenewLease(leaseOwner, heartbeatAt, leaseDuration);
        return await SaveRaceAsync(cancellationToken);
    }

    public async Task<bool> ReleaseAsync(
        Guid operationId,
        string leaseOwner,
        DateTimeOffset releasedAt,
        CancellationToken cancellationToken)
    {
        var operation = await dbContext.ProvisioningOperations
            .Include(entity => entity.Attempts)
            .SingleOrDefaultAsync(
                entity => entity.Id == operationId
                    && entity.LeaseOwner == leaseOwner
                    && entity.LeaseExpiresAt > releasedAt,
                cancellationToken);

        if (operation is null)
        {
            return false;
        }

        operation.ReleaseLease(leaseOwner, releasedAt);
        return await SaveRaceAsync(cancellationToken);
    }

    private async Task<ProvisioningOperation?> SaveRaceAsync(
        ProvisioningOperation operation,
        CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return operation;
        }
        catch (DbUpdateConcurrencyException)
        {
            return null;
        }
    }

    private async Task<bool> SaveRaceAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await dbContext.SaveChangesAsync(cancellationToken) > 0;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }
}
