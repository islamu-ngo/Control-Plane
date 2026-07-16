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

    [Test]
    public async Task RegistrationActor_ExposesOnlyItsPersistedVersionSevenChallengeIdentity()
    {
        Guid challengeId = Guid.Parse("01983000-0000-7000-8000-000000000011");
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim("sub", $"registration-challenge:{challengeId:D}"),
                    new Claim("registration_challenge_id", challengeId.ToString("D"))
                ],
                "RegistrationChallenge"))
        };
        context.Items[RequestContextKeys.CurrentActorKind] =
            CurrentActorKind.RegistrationChallenge;
        var actor = new HttpCurrentActor(new HttpContextAccessor { HttpContext = context });

        await Assert.That(actor.IsAuthenticated).IsTrue();
        await Assert.That(actor.Kind).IsEqualTo(CurrentActorKind.RegistrationChallenge);
        await Assert.That(actor.RegistrationChallengeId).IsEqualTo(challengeId);
        await Assert.That(actor.PartnerAccountId).IsNull();
        await Assert.That(actor.OperatorAccountId).IsNull();
        await Assert.That(actor.SupportGrantId).IsNull();
        await Assert.That(actor.Roles).IsEmpty();
        await Assert.That(actor.Scopes).IsEmpty();

        context.Items[RequestContextKeys.CurrentActorKind] = CurrentActorKind.HumanOperator;
        await Assert.That(actor.RegistrationChallengeId).IsNull();
    }
}
