// ABOUTME: Defines the operator HAL representation returned by enrollment and administration actions.
// ABOUTME: Materializes only Application-approved lifecycle and role mutation affordances.

using System.Text.Json.Serialization;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Features.Operators;
using Event.ControlPlane.Domain.Accounts;

namespace Event.ControlPlane.API.Operators;

public sealed record OperatorResource(
    Guid Id,
    string KeycloakSubject,
    OperatorAccountStatus Status,
    IReadOnlyList<OperatorRole> Roles,
    long Revision,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    [property: JsonPropertyName("_links")]
    IReadOnlyDictionary<string, ControlPlaneHalLink> Links)
{
    public static OperatorResource From(OperatorAccountView account) => From(account, null);

    public static OperatorResource From(OperatorAccountView account, string? selfHref)
    {
        var root = $"/api/operators/{account.Id:D}";
        var links = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal)
        {
            ["self"] = new(selfHref ?? root, HttpMethods.Get)
        };
        foreach (var action in account.AllowedActions)
        {
            switch (action)
            {
                case OperatorAction.Activate:
                    AddMutation(ControlPlaneMutationRelations.Activate, "activate");
                    break;
                case OperatorAction.Enable:
                    AddMutation(ControlPlaneMutationRelations.Enable, "enable");
                    break;
                case OperatorAction.Disable:
                    AddMutation(ControlPlaneMutationRelations.Disable, "disable");
                    break;
                case OperatorAction.GrantRole:
                    AddMutation(ControlPlaneMutationRelations.GrantRole, "roles/{role}/grant", templated: true);
                    break;
                case OperatorAction.RevokeRole:
                    AddMutation(ControlPlaneMutationRelations.RevokeRole, "roles/{role}/revoke", templated: true);
                    break;
                default:
                    throw new InvalidOperationException("The operator action is not registered.");
            }
        }

        return new(
            account.Id,
            account.KeycloakSubject,
            account.Status,
            account.Roles,
            account.Revision,
            account.CreatedAt,
            account.UpdatedAt,
            links);

        void AddMutation(string relation, string suffix, bool templated = false) =>
            ControlPlaneMutationRelations.Add(
                links,
                relation,
                $"{root}/{suffix}",
                HttpMethods.Post,
                "operator_account",
                templated,
                new CerbosResourceFacts(account.Id, Status: account.Status.ToString()));
    }
}
