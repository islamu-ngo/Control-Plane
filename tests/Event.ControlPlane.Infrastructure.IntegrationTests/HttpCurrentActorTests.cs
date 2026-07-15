// ABOUTME: Verifies the HTTP actor projects human authority only from DB enrichment state.
// ABOUTME: Keeps raw Keycloak roles coarse while preserving partner-machine claim bindings.

using System.Security.Claims;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Infrastructure.Authentication;
using Microsoft.AspNetCore.Http;

namespace Event.ControlPlane.Infrastructure.IntegrationTests;

public sealed class HttpCurrentActorTests
{
    [Test]
    public async Task HumanActor_UsesDatabaseProfileInsteadOfTokenRoles()
    {
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim("sub", "operator-subject"),
                    new Claim("role", "control-plane-operator"),
                    new Claim("role", "forged-application-role")
                ],
                "Bearer"))
        };
        context.Items[RequestContextKeys.CurrentActorKind] = CurrentActorKind.HumanOperator;
        context.Items[RequestContextKeys.CurrentActorProfile] = new CurrentActorProfile(
            Guid.Parse("01980f24-b800-7000-8000-000000000010"),
            OperatorAccountStatus.Active,
            new HashSet<string>([nameof(OperatorRole.Auditor)], StringComparer.Ordinal),
            null,
            null);
        var actor = new HttpCurrentActor(new HttpContextAccessor { HttpContext = context });

        await Assert.That(actor.Roles).IsEquivalentTo([nameof(OperatorRole.Auditor)]);
        await Assert.That(actor.OperatorStatus).IsEqualTo(OperatorAccountStatus.Active);
        await Assert.That(actor.Roles).DoesNotContain("control-plane-operator");
        await Assert.That(actor.Roles).DoesNotContain("forged-application-role");
    }
}
