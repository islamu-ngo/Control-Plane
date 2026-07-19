// ABOUTME: Defines persistence operations for bounded protected-credential file reconciliation.
// ABOUTME: Keeps reference-safety checks and claim state behind one focused repository boundary.

using Event.ControlPlane.Domain.Security;

namespace Event.ControlPlane.Application.Persistence;

public interface ICredentialFileIntentRepository
{
    Task<CredentialFileIntent?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<CredentialFileIntent?> ReloadAsync(Guid id, CancellationToken cancellationToken);

    Task<CredentialFileIntent?> GetByReferenceAsync(
        CredentialFileKind kind,
        string credentialReference,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<CredentialFileIntent>> ListDueAsync(
        DateTimeOffset dueAt,
        int maximumCount,
        CancellationToken cancellationToken);

    Task<bool> IsReferenceBoundAsync(
        CredentialFileKind kind,
        string credentialReference,
        CancellationToken cancellationToken);

    Task AddAsync(CredentialFileIntent intent, CancellationToken cancellationToken);

    void Remove(CredentialFileIntent intent);
}
