// ABOUTME: Defines dispatch of outbox messages only after their transaction commits.
// ABOUTME: Keeps external delivery separate from Application transaction ownership.

namespace ControlPlane.Application.Persistence;

public interface IOutboxDispatcher
{
    Task DispatchCommittedAsync(
        IReadOnlyCollection<Guid> messageIds,
        CancellationToken cancellationToken);
}
