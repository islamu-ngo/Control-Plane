// ABOUTME: Represents an optimistic transaction race without exposing EF Core to Application handlers.
// ABOUTME: Lets a use case resolve a known concurrent winner separately from commit uncertainty.

namespace Event.ControlPlane.Application.Persistence;

public sealed class UnitOfWorkConcurrencyException(Exception innerException)
    : Exception("The transaction lost an optimistic concurrency race.", innerException);
