// ABOUTME: Implements the IIncidentRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Observability;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class IncidentRepository(ControlPlaneDbContext dbContext) :
    IIncidentRepository
{
    Task<Incident?> IIncidentRepository.GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Incidents
            .Include(entity => entity.Timeline)
            .SingleOrDefaultAsync(entity => entity.Id == id, cancellationToken);

    public Task<Incident?> GetUnresolvedAsync(
        Guid partnerAccountId,
        Guid managedEventInstanceId,
        string code,
        CancellationToken cancellationToken) =>
        dbContext.Incidents
            .Include(entity => entity.Timeline)
            .SingleOrDefaultAsync(
                entity => entity.PartnerAccountId == partnerAccountId
                    && entity.ManagedEventInstanceId == managedEventInstanceId
                    && entity.Code == code
                    && entity.Status != IncidentStatus.Resolved,
                cancellationToken);

    public Task<bool> HasAnyUnresolvedAsync(
        Guid partnerAccountId,
        Guid managedEventInstanceId,
        IReadOnlyCollection<string> codes,
        CancellationToken cancellationToken) =>
        dbContext.Incidents.AnyAsync(
            entity => entity.PartnerAccountId == partnerAccountId
                && entity.ManagedEventInstanceId == managedEventInstanceId
                && codes.Contains(entity.Code)
                && entity.Status != IncidentStatus.Resolved,
            cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, int>> CountUnresolvedByManagedInstancesAsync(
        Guid partnerAccountId,
        IReadOnlyCollection<Guid> managedEventInstanceIds,
        CancellationToken cancellationToken)
    {
        if (managedEventInstanceIds.Count == 0)
        {
            return new Dictionary<Guid, int>();
        }

        return await dbContext.Incidents
            .AsNoTracking()
            .Where(entity => entity.PartnerAccountId == partnerAccountId
                && managedEventInstanceIds.Contains(entity.ManagedEventInstanceId)
                && entity.Status != IncidentStatus.Resolved)
            .GroupBy(entity => entity.ManagedEventInstanceId)
            .ToDictionaryAsync(group => group.Key, group => group.Count(), cancellationToken);
    }

    public Task<PaginatedResult<Incident>> ListAsync(
        IQuerySpecification<Incident> specification,
        CancellationToken cancellationToken) =>
        dbContext.Incidents.AsNoTracking().ToPageAsync(specification, cancellationToken);

    public async Task AddAsync(Incident incident, CancellationToken cancellationToken) =>
        await dbContext.Incidents.AddAsync(incident, cancellationToken);

    public async Task<bool> TryAddAsync(Incident incident, CancellationToken cancellationToken)
    {
        if (dbContext.Database.CurrentTransaction is not null)
        {
            var lockKey = $"{incident.PartnerAccountId:D}:{incident.ManagedEventInstanceId:D}:{incident.Code}";
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, {0x494E434944454E54L}))",
                cancellationToken);
            if (await dbContext.Incidents.AnyAsync(
                    existing => existing.PartnerAccountId == incident.PartnerAccountId
                        && existing.ManagedEventInstanceId == incident.ManagedEventInstanceId
                        && existing.Code == incident.Code
                        && existing.Status != IncidentStatus.Resolved,
                    cancellationToken))
            {
                return false;
            }

            await dbContext.Incidents.AddAsync(incident, cancellationToken);
            return true;
        }

        await dbContext.Incidents.AddAsync(incident, cancellationToken);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (IsIncidentScopeConflict(exception))
        {
            foreach (var entry in incident.Timeline)
            {
                dbContext.Entry(entry).State = EntityState.Detached;
            }

            dbContext.Entry(incident).State = EntityState.Detached;

            return false;
        }
    }

    private static bool IsIncidentScopeConflict(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "ix_incidents_unresolved_scope"
        };

}
