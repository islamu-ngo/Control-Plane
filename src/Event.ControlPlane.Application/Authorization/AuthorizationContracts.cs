// ABOUTME: Marks protected Application requests and carries redacted authorization failures.
// ABOUTME: Keeps the centralized Cerbos behavior independent from API exception handling.

using Event.ControlPlane.Application.Common;

namespace Event.ControlPlane.Application.Authorization;

public interface IAuthorizedRequest;

public sealed class RequestAuthorizationException(ApplicationError error) : Exception(error.RedactedMessage)
{
    public ApplicationError Error { get; } = error;
}
