// ABOUTME: Coordinates staged credential references with atomic business binding and durable deletion.
// ABOUTME: Owns no secret material and never performs filesystem effects inside database transactions.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Security;
using Microsoft.Extensions.Logging;

namespace Event.ControlPlane.Application.Security;

public sealed class CredentialFileIntentCoordinator(
    ICredentialFileIntentRepository intents,
    IUnitOfWork unitOfWork,
    IClock clock,
    ILogger<CredentialFileIntentCoordinator> logger)
{
    public static readonly TimeSpan StagingLifetime = TimeSpan.FromMinutes(5);

    public async Task<IReadOnlyList<CredentialFileIntent>> StageAsync(
        IReadOnlyList<(CredentialFileKind Kind, string Reference)> references,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(references);
        if (references.Count == 0)
        {
            throw new ArgumentException("At least one credential reference must be staged.", nameof(references));
        }

        var now = clock.UtcNow;
        var staged = references.Select(reference => CreateStaged(reference, now)).ToArray();
        await unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                foreach (var intent in staged)
                {
                    await intents.AddAsync(intent, token);
                }
            },
            cancellationToken);
        return staged;
    }

    public async Task<CredentialFileIntent> StageInCurrentTransactionAsync(
        CredentialFileKind kind,
        string credentialReference,
        CancellationToken cancellationToken)
    {
        var staged = CreateStaged((kind, credentialReference), clock.UtcNow);
        await intents.AddAsync(staged, cancellationToken);
        return staged;
    }

    public async Task BindInCurrentTransactionAsync(
        Guid intentId,
        CancellationToken cancellationToken)
    {
        var intent = await intents.ReloadAsync(intentId, cancellationToken)
            ?? throw new InvalidOperationException("The staged credential intent is unavailable.");
        intent.EnsureBindable(clock.UtcNow);
        intents.Remove(intent);
    }

    public async Task QueueDeleteInCurrentTransactionAsync(
        CredentialFileKind kind,
        string credentialReference,
        CancellationToken cancellationToken)
    {
        var existing = await intents.GetByReferenceAsync(
            kind,
            credentialReference,
            cancellationToken);
        if (existing is null)
        {
            await intents.AddAsync(
                CredentialFileIntent.CreateDelete(kind, credentialReference, clock.UtcNow),
                cancellationToken);
            return;
        }

        existing.RequestCleanup(clock.UtcNow);
    }

    public Task AbandonAsync(
        IEnumerable<Guid> intentIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(intentIds);
        Guid[] ids = intentIds.Distinct().ToArray();
        return unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                foreach (Guid id in ids)
                {
                    var intent = await intents.ReloadAsync(id, token);
                    if (intent is not null
                        && intent.Status == CredentialFileIntentStatus.Pending)
                    {
                        intent.RequestCleanup(clock.UtcNow);
                    }
                }
            },
            cancellationToken);
    }

    public async Task AbandonBestEffortAsync(IEnumerable<Guid> intentIds)
    {
        try
        {
            await AbandonAsync(intentIds, CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "Credential file cleanup remains pending after {FailureType}.",
                exception.GetType().Name);
        }
    }

    private static CredentialFileIntent CreateStaged(
        (CredentialFileKind Kind, string Reference) reference,
        DateTimeOffset now) =>
        CredentialFileIntent.CreateStaged(
            reference.Kind,
            reference.Reference,
            now,
            now.Add(StagingLifetime));
}
