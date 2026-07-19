// ABOUTME: Authenticates the dedicated registration header against one persisted instance challenge.
// ABOUTME: Creates only a bounded registration principal without consuming the one-time challenge.

using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.API.OpenApi;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Registration;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Event.ControlPlane.API.ManagedInstances;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class RegistrationChallengeAuthenticationAttribute()
    : TypeFilterAttribute(typeof(RegistrationChallengeAuthenticationFilter)), IActionModelConvention
{
    public void Apply(ActionModel action)
    {
        foreach (SelectorModel selector in action.Selectors)
        {
            selector.EndpointMetadata.Add(new RegistrationChallengeAuthenticationMetadata());
        }
    }
}

internal sealed class RegistrationChallengeAuthenticationFilter(
    IRegistrationChallengeRepository challenges,
    IClock clock) : IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        HttpRequest request = context.HttpContext.Request;
        if (!request.Headers.TryGetValue(ManagedInstanceRegistrationHeaders.Challenge, out var values)
            || values.Count != 1
            || values[0] is not { Length: > 0 and <= 256 } token
            || string.IsNullOrWhiteSpace(token))
        {
            throw InvalidChallenge();
        }

        if (!Guid.TryParse(context.RouteData.Values["managedEventInstanceId"]?.ToString(), out Guid instanceId)
            || instanceId.Version != 7)
        {
            throw InvalidChallenge();
        }

        RegistrationChallenge? challenge = await challenges.GetAuthenticatableByInstanceIdAsync(
            instanceId,
            context.HttpContext.RequestAborted);
        byte[] candidateHash = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        bool matches = challenge is not null
            && (challenge.IsAuthenticatable(candidateHash, clock.UtcNow)
                || challenge.Status == RegistrationChallengeStatus.Consumed
                && CryptographicOperations.FixedTimeEquals(
                    candidateHash,
                    challenge.ChallengeHash));
        if (!matches)
        {
            throw InvalidChallenge();
        }

        string subject = $"registration-challenge:{challenge!.Id:D}";
        var identity = new ClaimsIdentity(
            [
                new Claim("sub", subject),
                new Claim("registration_challenge_id", challenge.Id.ToString("D"))
            ],
            nameof(CurrentActorKind.RegistrationChallenge),
            "sub",
            ClaimTypes.Role);
        context.HttpContext.User = new ClaimsPrincipal(identity);
        context.HttpContext.Items[RequestContextKeys.CurrentActorKind] =
            CurrentActorKind.RegistrationChallenge;
    }

    private static RequestAuthorizationException InvalidChallenge() =>
        new(new ApplicationError(
            "registration_challenge_invalid",
            ApplicationErrorCategory.Authentication,
            "The registration challenge is invalid or no longer active."));
}
