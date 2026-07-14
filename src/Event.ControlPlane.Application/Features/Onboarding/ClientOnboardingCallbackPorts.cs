// ABOUTME: Defines callback endpoint validation and signed HTTPS delivery boundaries for onboarding.
// ABOUTME: Keeps DNS, protected-secret access, and network transport outside Application transactions.

using Event.ControlPlane.Domain.Onboarding;

namespace Event.ControlPlane.Application.Features.Onboarding;

public interface ICallbackEndpointPolicy
{
    Task<bool> IsAllowedAsync(Uri endpoint, CancellationToken cancellationToken);
}

public sealed record CallbackSendResult(
    bool Delivered,
    bool PermanentFailure,
    string? FailureCode,
    Guid SigningKeyId,
    int SigningKeyVersion);

public interface IClientOnboardingCallbackSender
{
    Task<CallbackSendResult> SendAsync(
        CallbackSubscription subscription,
        ClientOnboardingCallbackDelivery delivery,
        CancellationToken cancellationToken);
}
