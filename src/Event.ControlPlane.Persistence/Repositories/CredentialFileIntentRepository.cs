// ABOUTME: Persists credential-file intents and performs bounded reference-safety checks.
// ABOUTME: Treats revoked metadata as deletion-ready while retaining every live business reference.

using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Registration;
using Event.ControlPlane.Domain.Security;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.Persistence.Repositories;

internal sealed class CredentialFileIntentRepository(ControlPlaneDbContext dbContext)
    : ICredentialFileIntentRepository
{
    public Task<CredentialFileIntent?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        dbContext.CredentialFileIntents.SingleOrDefaultAsync(
            intent => intent.Id == id,
            cancellationToken);

    public async Task<CredentialFileIntent?> ReloadAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var tracked = dbContext.CredentialFileIntents.Local.SingleOrDefault(intent => intent.Id == id);
        if (tracked is null)
        {
            return await GetByIdAsync(id, cancellationToken);
        }

        await dbContext.Entry(tracked).ReloadAsync(cancellationToken);
        return tracked;
    }

    public Task<CredentialFileIntent?> GetByReferenceAsync(
        CredentialFileKind kind,
        string credentialReference,
        CancellationToken cancellationToken) =>
        dbContext.CredentialFileIntents.SingleOrDefaultAsync(
            intent => intent.Kind == kind && intent.CredentialReference == credentialReference,
            cancellationToken);

    public async Task<IReadOnlyList<CredentialFileIntent>> ListDueAsync(
        DateTimeOffset dueAt,
        int maximumCount,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumCount);
        return await dbContext.CredentialFileIntents
            .AsNoTracking()
            .Where(intent => intent.DueAt <= dueAt
                && (intent.Status == CredentialFileIntentStatus.Pending
                    || intent.Status == CredentialFileIntentStatus.Claimed
                        && intent.ClaimExpiresAt <= dueAt))
            .OrderBy(intent => intent.DueAt)
            .ThenBy(intent => intent.CreatedAt)
            .ThenBy(intent => intent.Id)
            .Take(maximumCount)
            .ToListAsync(cancellationToken);
    }

    public Task<bool> IsReferenceBoundAsync(
        CredentialFileKind kind,
        string credentialReference,
        CancellationToken cancellationToken) => kind switch
    {
        CredentialFileKind.Connector => dbContext.InfrastructureConnections.AnyAsync(
            connection => connection.CredentialReference == credentialReference
                && connection.Status != InfrastructureConnectionStatus.Revoked,
            cancellationToken),
        CredentialFileKind.Machine => dbContext.MachineCredentialMetadata.AnyAsync(
            credential => credential.CredentialReference == credentialReference
                && credential.Status != MachineCredentialStatus.Revoked,
            cancellationToken),
        CredentialFileKind.DeploymentBootstrap => dbContext.ControlPlaneInitialization.AnyAsync(
            initialization =>
                initialization.DeploymentSecretCredentialReference == credentialReference,
            cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public async Task AddAsync(
        CredentialFileIntent intent,
        CancellationToken cancellationToken) =>
        await dbContext.CredentialFileIntents.AddAsync(intent, cancellationToken);

    public void Remove(CredentialFileIntent intent) =>
        dbContext.CredentialFileIntents.Remove(intent);
}
