// ABOUTME: Defines the Application transaction boundary for atomic use-case work.
// ABOUTME: Makes transaction ownership explicit without exposing persistence implementation details.

namespace Event.ControlPlane.Application.Persistence;

public interface IUnitOfWork
{
    Task ExecuteInTransactionAsync(
        Func<CancellationToken, Task> operation,
        CancellationToken cancellationToken);

    Task<T> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken);
}
