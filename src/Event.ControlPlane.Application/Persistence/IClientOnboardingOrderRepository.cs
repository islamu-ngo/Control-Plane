// ABOUTME: Defines the client-onboarding order persistence port for the Application layer.
// ABOUTME: Keeps ClientOnboardingOrder entity access behind a repository boundary.

using Event.ControlPlane.Domain.Onboarding;

namespace Event.ControlPlane.Application.Persistence;

public interface IClientOnboardingOrderRepository
{
    Task<int> CountActiveByCustomerAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        CancellationToken cancellationToken);
    Task<int> CountActiveDedicatedReservationsByCustomerAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        CancellationToken cancellationToken) =>
        Task.FromResult(0);
    Task<bool> HasActiveDedicatedReservationAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        Guid orderId,
        Guid rootOperationId,
        CancellationToken cancellationToken) =>
        Task.FromResult(false);
    Task<ClientOnboardingOrder?> GetAsync(
        Guid partnerAccountId,
        Guid orderId,
        CancellationToken cancellationToken);
    Task<ClientOnboardingOrder?> ReloadAsync(
        Guid partnerAccountId,
        Guid orderId,
        CancellationToken cancellationToken) =>
        GetAsync(partnerAccountId, orderId, cancellationToken);
    Task<ClientOnboardingOrder?> GetByExternalReferenceAsync(
        Guid partnerAccountId,
        string externalSource,
        string externalReference,
        CancellationToken cancellationToken);
    Task<ClientOnboardingOrder?> GetByOperationIdAsync(
        Guid operationId,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<ClientOnboardingOrder>> ListByCustomerAsync(
        Guid partnerAccountId,
        Guid customerAccountId,
        int maximumCount,
        CancellationToken cancellationToken);
    Task<bool> TryAddAsync(ClientOnboardingOrder order, CancellationToken cancellationToken);
}
