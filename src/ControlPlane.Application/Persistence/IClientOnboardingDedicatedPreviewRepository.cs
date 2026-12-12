// ABOUTME: Defines the dedicated-preview persistence port for client onboarding.
// ABOUTME: Keeps ClientOnboardingDedicatedPreview entity access behind a repository boundary.

using ControlPlane.Domain.Onboarding;

namespace ControlPlane.Application.Persistence;

public interface IClientOnboardingDedicatedPreviewRepository
{
    Task<ClientOnboardingDedicatedPreview?> GetAsync(
        Guid partnerAccountId,
        Guid previewId,
        CancellationToken cancellationToken);
    Task AddAsync(ClientOnboardingDedicatedPreview preview, CancellationToken cancellationToken);
}
