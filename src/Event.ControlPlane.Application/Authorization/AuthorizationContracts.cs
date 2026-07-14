// ABOUTME: Defines fail-closed request authorization contracts for MediatR Application use cases.
// ABOUTME: Requires one typed authorizer per protected request and exposes only redacted denial errors.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;

namespace Event.ControlPlane.Application.Authorization;

public interface IAuthorizedRequest;

public interface IRequestAuthorizer<in TRequest>
{
    Task<AuthorizationDecision> AuthorizeAsync(
        TRequest request,
        ICurrentActor actor,
        CancellationToken cancellationToken);
}

public sealed record AuthorizationDecision
{
    private AuthorizationDecision(bool isAllowed, ApplicationError? error)
    {
        if (isAllowed == (error is not null))
        {
            throw new ArgumentException("Allowed decisions cannot contain errors and denied decisions require one.");
        }

        IsAllowed = isAllowed;
        Error = error;
    }

    public bool IsAllowed { get; }
    public ApplicationError? Error { get; }

    public static AuthorizationDecision Allow() => new(true, null);

    public static AuthorizationDecision Deny(string code, string redactedMessage) =>
        new(
            false,
            new ApplicationError(
                code,
                ApplicationErrorCategory.Authorization,
                redactedMessage));
}

public sealed class RequestAuthorizationException(ApplicationError error) : Exception(error.RedactedMessage)
{
    public ApplicationError Error { get; } = error;
}
