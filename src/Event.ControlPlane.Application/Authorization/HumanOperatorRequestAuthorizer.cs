// ABOUTME: Authorizes protected partner operations from normalized human-operator role and scope data.
// ABOUTME: Keeps identity-provider claims and HTTP policy objects outside individual Application handlers.

using Event.ControlPlane.Application.Abstractions;

namespace Event.ControlPlane.Application.Authorization;

internal sealed class HumanOperatorRequestAuthorizer<TRequest> : IRequestAuthorizer<TRequest>
    where TRequest : IAuthorizedRequest
{
    private const string OperatorRole = "control-plane-operator";
    private const string OperatorScope = "control-plane.operator";

    public Task<AuthorizationDecision> AuthorizeAsync(
        TRequest request,
        ICurrentActor actor,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(
            actor.IsAuthenticated
            && actor.Kind == CurrentActorKind.HumanOperator
            && !string.IsNullOrWhiteSpace(actor.Subject)
            && actor.Roles.Contains(OperatorRole)
            && actor.Scopes.Contains(OperatorScope)
                ? AuthorizationDecision.Allow()
                : AuthorizationDecision.Deny(
                    "operator_authority_required",
                    "Human operator authority is required."));
    }
}
