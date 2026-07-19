// ABOUTME: Enforces the closed authorization catalog through one centralized Cerbos decision boundary.
// ABOUTME: Fails closed on missing context, not-found resources, denial, and provider unavailability.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using MediatR;

namespace Event.ControlPlane.Application.Behaviors;

public sealed class AuthorizationBehavior<TRequest, TResponse>(
    ICurrentActor currentActor,
    ICerbosDecisionClient decisionClient,
    IEnumerable<IAuthorizationResourceFactsContributor<TRequest>> resourceContributors)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        ControlPlaneAuthorizationCatalogEntry[] entries = ControlPlaneAuthorizationCatalog.Entries
            .Where(entry => entry.RequestType == typeof(TRequest))
            .Take(2)
            .ToArray();
        if (entries.Length == 0
            && ControlPlaneAuthorizationCatalog.UnrestrictedRequestTypes.Contains(typeof(TRequest)))
        {
            return await next(cancellationToken);
        }

        if (entries.Length != 1)
        {
            throw Denied(
                entries.Length == 0
                    ? "authorization_classification_missing"
                    : "authorization_classification_ambiguous",
                ApplicationErrorCategory.Authorization,
                "The request is not authorized.");
        }

        if (!currentActor.IsAuthenticated || string.IsNullOrWhiteSpace(currentActor.Subject))
        {
            throw Denied(
                "authorization_actor_required",
                ApplicationErrorCategory.Authentication,
                "Authentication is required.");
        }

        ControlPlaneAuthorizationCatalogEntry entry = entries[0];
        if (!ActorKindMatches(entry.Classification, currentActor.Kind))
        {
            throw Denied(
                "authorization_actor_kind_invalid",
                ApplicationErrorCategory.Authorization,
                "The request is not authorized.");
        }

        CerbosResource resource;
        if (entry.ResourceAttributes == ControlPlaneResourceAttributes.None)
        {
            resource = CerbosAuthorizationContextMapper.MapResource(entry, new CerbosResourceFacts());
        }
        else
        {
            IAuthorizationResourceFactsContributor<TRequest>[] contributors = resourceContributors
                .Take(2)
                .ToArray();
            if (contributors.Length != 1)
            {
                throw Denied(
                    contributors.Length == 0
                        ? "authorization_context_missing"
                        : "authorization_context_ambiguous",
                    ApplicationErrorCategory.Authorization,
                    "The request is not authorized.");
            }

            CerbosResourceContextResult context = await CerbosAuthorizationContextMapper.LoadResourceAsync(
                entry,
                request,
                contributors[0],
                cancellationToken);
            if (!context.IsFound)
            {
                throw Denied(
                    "authorization_resource_not_found",
                    ApplicationErrorCategory.NotFound,
                    "The resource was not found.");
            }

            resource = context.Resource!;
        }

        CerbosDecisionResult decision = await decisionClient.CheckAsync(
            new CerbosCheck(
                CerbosAuthorizationContextMapper.MapPrincipal(entry, currentActor),
                resource,
                new CerbosAction(entry.Action)),
            cancellationToken);
        if (decision.Outcome != CerbosDecisionOutcome.Allow)
        {
            throw decision.Outcome == CerbosDecisionOutcome.Unavailable
                ? Denied(
                    "authorization_service_unavailable",
                    ApplicationErrorCategory.Dependency,
                    "Authorization is temporarily unavailable.")
                : Denied(
                    "authorization_denied",
                    ApplicationErrorCategory.Authorization,
                    "The request is not authorized.");
        }

        return await next(cancellationToken);
    }

    private static RequestAuthorizationException Denied(
        string code,
        ApplicationErrorCategory category,
        string message) =>
        new(new ApplicationError(code, category, message));

    private static bool ActorKindMatches(
        ControlPlaneAuthorizationClassification classification,
        CurrentActorKind kind) => classification switch
        {
            ControlPlaneAuthorizationClassification.HumanOperator
                or ControlPlaneAuthorizationClassification.OperatorEnrollment
                or ControlPlaneAuthorizationClassification.OwnerOperator
                or ControlPlaneAuthorizationClassification.BootstrapHuman =>
                kind == CurrentActorKind.HumanOperator,
            ControlPlaneAuthorizationClassification.PartnerMachine =>
                kind == CurrentActorKind.PartnerMachine,
            ControlPlaneAuthorizationClassification.RegistrationChallenge =>
                kind == CurrentActorKind.RegistrationChallenge,
            ControlPlaneAuthorizationClassification.Unrestricted => true,
            _ => false
        };
}
