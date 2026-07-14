// ABOUTME: Enforces authentication and exactly one typed authorizer for protected MediatR requests.
// ABOUTME: Fails closed on missing actors, missing or duplicate authorizers, and explicit authorization denial.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using MediatR;

namespace Event.ControlPlane.Application.Behaviors;

public sealed class AuthorizationBehavior<TRequest, TResponse>(
    ICurrentActor currentActor,
    IEnumerable<IRequestAuthorizer<TRequest>> authorizers)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        if (request is not IAuthorizedRequest)
        {
            return await next(cancellationToken);
        }

        if (!currentActor.IsAuthenticated || string.IsNullOrWhiteSpace(currentActor.Subject))
        {
            throw Denied(
                "authorization_actor_required",
                ApplicationErrorCategory.Authentication,
                "Authentication is required.");
        }

        var requestAuthorizers = authorizers.Take(2).ToArray();
        if (requestAuthorizers.Length == 0)
        {
            throw Denied(
                "authorization_handler_missing",
                ApplicationErrorCategory.Authorization,
                "The request is not authorized.");
        }

        if (requestAuthorizers.Length > 1)
        {
            throw Denied(
                "authorization_handler_ambiguous",
                ApplicationErrorCategory.Authorization,
                "The request is not authorized.");
        }

        var decision = await requestAuthorizers[0].AuthorizeAsync(request, currentActor, cancellationToken);
        if (!decision.IsAllowed)
        {
            throw new RequestAuthorizationException(
                decision.Error
                ?? new ApplicationError(
                    "authorization_denied",
                    ApplicationErrorCategory.Authorization,
                    "The request is not authorized."));
        }

        return await next(cancellationToken);
    }

    private static RequestAuthorizationException Denied(
        string code,
        ApplicationErrorCategory category,
        string message) =>
        new(new ApplicationError(code, category, message));
}
