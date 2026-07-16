// ABOUTME: Implements the IManagedEventInstanceRepository persistence port with the original EF Core semantics.
// ABOUTME: Keeps entity access isolated behind its capability-specific Application boundary.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Deployments;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class ManagedEventInstanceRepository(ControlPlaneDbContext dbContext) :
    IManagedEventInstanceRepository
{
    Task<ManagedEventInstance?> IManagedEventInstanceRepository.GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        dbContext.ManagedEventInstances.SingleOrDefaultAsync(entity => entity.Id == id, cancellationToken);

    async Task<ManagedEventInstance?> IManagedEventInstanceRepository.ReloadAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var tracked = dbContext.ManagedEventInstances.Local.SingleOrDefault(entity => entity.Id == id);
        if (tracked is null)
        {
            return await dbContext.ManagedEventInstances.SingleOrDefaultAsync(
                entity => entity.Id == id,
                cancellationToken);
        }

        await dbContext.Entry(tracked).ReloadAsync(cancellationToken);
        return tracked;
    }

    public Task<int> CountByCustomerAsync(
        Guid customerAccountId,
        CancellationToken cancellationToken) =>
        dbContext.ManagedEventInstances.CountAsync(
            entity => entity.CustomerAccountId == customerAccountId,
            cancellationToken);

    public Task<int> CountActiveByCustomerAsync(
        Guid customerAccountId,
        CancellationToken cancellationToken) =>
        dbContext.ManagedEventInstances.CountAsync(
            entity => entity.CustomerAccountId == customerAccountId
                && entity.RegistrationState != InstanceRegistrationState.Revoked,
            cancellationToken);

    public Task<ManagedEventInstance?> GetByDeploymentIdAsync(Guid deploymentId, CancellationToken cancellationToken) =>
        dbContext.ManagedEventInstances.SingleOrDefaultAsync(
            entity => entity.DeploymentId == deploymentId,
            cancellationToken);

    public Task<ManagedEventInstance?> GetByPublicEndpointAsync(
        Uri publicEndpoint,
        CancellationToken cancellationToken) =>
        dbContext.ManagedEventInstances.SingleOrDefaultAsync(
            entity => entity.PublicEndpoint == publicEndpoint,
            cancellationToken);

    public Task<PaginatedResult<ManagedEventInstance>> ListAsync(
        IQuerySpecification<ManagedEventInstance> specification,
        CancellationToken cancellationToken) =>
        dbContext.ManagedEventInstances.AsNoTracking().ToPageAsync(specification, cancellationToken);

    public async Task AddAsync(ManagedEventInstance instance, CancellationToken cancellationToken) =>
        await dbContext.ManagedEventInstances.AddAsync(instance, cancellationToken);

}
