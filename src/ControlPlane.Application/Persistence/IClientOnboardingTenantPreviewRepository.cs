// ABOUTME: Defines the tenant-preview persistence port for client onboarding.
// ABOUTME: Keeps ClientOnboardingTenantPreview entity access behind a repository boundary.

using ControlPlane.Domain.Onboarding;

namespace ControlPlane.Application.Persistence;

public interface IClientOnboardingTenantPreviewRepository
{
    Task<ClientOnboardingTenantPreview?> GetAsync(
        Guid partnerAccountId,
        Guid previewId,
        CancellationToken cancellationToken);
    Task AddAsync(ClientOnboardingTenantPreview preview, CancellationToken cancellationToken);
}
