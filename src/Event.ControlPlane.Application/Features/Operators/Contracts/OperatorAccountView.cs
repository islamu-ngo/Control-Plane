// ABOUTME: Defines operator identity, status, roles, revision, and allowed actions.
// ABOUTME: Preserves the existing operator administration response contract.

using Event.ControlPlane.Domain.Accounts;

namespace Event.ControlPlane.Application.Features.Operators;

public sealed record OperatorAccountView(
    Guid Id,
    string KeycloakSubject,
    OperatorAccountStatus Status,
    IReadOnlyList<OperatorRole> Roles,
    long Revision,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlySet<OperatorAction> AllowedActions);
