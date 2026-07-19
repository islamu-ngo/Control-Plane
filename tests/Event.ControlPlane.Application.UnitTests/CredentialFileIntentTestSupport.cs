// ABOUTME: Provides an in-memory credential-intent repository for Application behavior tests.
// ABOUTME: Lets handler tests assert durable stage/bind/delete transitions without filesystem secrets.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Security;
using Microsoft.Extensions.Logging.Abstractions;

namespace Event.ControlPlane.Application.UnitTests;

internal static class CredentialFileIntentTestSupport
{
    public static (CredentialFileIntentCoordinator Coordinator, TestCredentialFileIntentRepository Repository)
        Create(IUnitOfWork unitOfWork, IClock clock)
    {
        var repository = new TestCredentialFileIntentRepository();
        return (
            new CredentialFileIntentCoordinator(
                repository,
                unitOfWork,
                clock,
                NullLogger<CredentialFileIntentCoordinator>.Instance),
            repository);
    }
}

internal sealed class TestCredentialFileIntentRepository : ICredentialFileIntentRepository
{
    private readonly Dictionary<Guid, CredentialFileIntent> _values = [];
    private readonly HashSet<(CredentialFileKind Kind, string Reference)> _boundReferences = [];
    private readonly Dictionary<Guid, CredentialFileIntent> _removed = [];

    public IReadOnlyCollection<CredentialFileIntent> Values => _values.Values;

    public void SetReferenceBound(
        CredentialFileKind kind,
        string credentialReference,
        bool bound)
    {
        var key = (kind, credentialReference);
        if (bound)
        {
            _boundReferences.Add(key);
        }
        else
        {
            _boundReferences.Remove(key);
        }
    }

    public void RestoreRemoved()
    {
        foreach (var (id, intent) in _removed)
        {
            _values[id] = intent;
        }

        _removed.Clear();
    }

    public Task<CredentialFileIntent?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        Task.FromResult(_values.GetValueOrDefault(id));

    public Task<CredentialFileIntent?> ReloadAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        GetByIdAsync(id, cancellationToken);

    public Task<CredentialFileIntent?> GetByReferenceAsync(
        CredentialFileKind kind,
        string credentialReference,
        CancellationToken cancellationToken) =>
        Task.FromResult(_values.Values.SingleOrDefault(intent =>
            intent.Kind == kind
            && string.Equals(intent.CredentialReference, credentialReference, StringComparison.Ordinal)));

    public Task<IReadOnlyList<CredentialFileIntent>> ListDueAsync(
        DateTimeOffset dueAt,
        int maximumCount,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CredentialFileIntent>>(_values.Values
            .Where(intent => intent.DueAt <= dueAt
                && (intent.Status == CredentialFileIntentStatus.Pending
                    || intent.Status == CredentialFileIntentStatus.Claimed
                        && intent.ClaimExpiresAt <= dueAt))
            .OrderBy(intent => intent.DueAt)
            .Take(maximumCount)
            .ToArray());

    public Task<bool> IsReferenceBoundAsync(
        CredentialFileKind kind,
        string credentialReference,
        CancellationToken cancellationToken) =>
        Task.FromResult(_boundReferences.Contains((kind, credentialReference)));

    public Task AddAsync(CredentialFileIntent intent, CancellationToken cancellationToken)
    {
        _values[intent.Id] = intent;
        return Task.CompletedTask;
    }

    public void Remove(CredentialFileIntent intent)
    {
        if (_values.Remove(intent.Id))
        {
            _removed[intent.Id] = intent;
        }
    }
}
