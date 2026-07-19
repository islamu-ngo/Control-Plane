// ABOUTME: Implements the IRegistrationChallengeRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Registration;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class RegistrationChallengeRepository(ControlPlaneDbContext dbContext) :
    IRegistrationChallengeRepository
{
    public Task<RegistrationChallenge?> GetActiveByInstanceIdAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken) =>
        dbContext.RegistrationChallenges.SingleOrDefaultAsync(
            entity => entity.ManagedEventInstanceId == managedEventInstanceId
                && entity.Status == RegistrationChallengeStatus.Active,
            cancellationToken);

    public async Task<RegistrationChallenge?> GetAuthenticatableByInstanceIdAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken)
    {
        RegistrationChallenge? active = await GetActiveByInstanceIdAsync(
            managedEventInstanceId,
            cancellationToken);
        return active ?? await dbContext.RegistrationChallenges
            .Where(entity => entity.ManagedEventInstanceId == managedEventInstanceId
                && entity.Status == RegistrationChallengeStatus.Consumed)
            .OrderByDescending(entity => entity.ConsumedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    Task<RegistrationChallenge?> IRegistrationChallengeRepository.GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        dbContext.RegistrationChallenges.SingleOrDefaultAsync(
            entity => entity.Id == id,
            cancellationToken);

    public async Task<RegistrationChallenge?> ReloadAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var tracked = dbContext.RegistrationChallenges.Local.SingleOrDefault(entity => entity.Id == id);
        if (tracked is null)
        {
            return await dbContext.RegistrationChallenges.SingleOrDefaultAsync(
                entity => entity.Id == id,
                cancellationToken);
        }

        await dbContext.Entry(tracked).ReloadAsync(cancellationToken);
        return tracked;
    }

    public async Task<IReadOnlyList<RegistrationChallenge>> ListCleanupDueAsync(
        DateTimeOffset dueAt,
        int maximumCount,
        CancellationToken cancellationToken) =>
        await dbContext.RegistrationChallenges
            .AsNoTracking()
            .Where(entity =>
                (entity.CleanupState == RegistrationChallengeCleanupState.Pending
                    && entity.NextCleanupAttemptAt <= dueAt)
                || (entity.CleanupState == RegistrationChallengeCleanupState.NotRequired
                    && ((entity.Status == RegistrationChallengeStatus.Active
                            && entity.ExpiresAt <= dueAt)
                        || entity.Status == RegistrationChallengeStatus.Consumed
                        || entity.Status == RegistrationChallengeStatus.Expired
                        || entity.Status == RegistrationChallengeStatus.AttemptsExhausted)))
            .OrderBy(entity => entity.NextCleanupAttemptAt ?? entity.ExpiresAt)
            .ThenBy(entity => entity.Id)
            .Take(maximumCount)
            .ToListAsync(cancellationToken);

    public async Task AddAsync(RegistrationChallenge challenge, CancellationToken cancellationToken) =>
        await dbContext.RegistrationChallenges.AddAsync(challenge, cancellationToken);

}
