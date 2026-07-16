// ABOUTME: Defines trusted actor, time, and UUID abstractions consumed by Application use cases.
// ABOUTME: Projects only typed identity and authority metadata, never claims principals, tokens, or HTTP state.

namespace Event.ControlPlane.Application.Abstractions;

using Event.ControlPlane.Domain.Accounts;

public enum CurrentActorKind
{
    Unknown,
    HumanOperator,
    PartnerMachine,
    RegistrationChallenge,
    EventMachine,
    Service
}

public interface ICurrentActor
{
    bool IsAuthenticated { get; }
    CurrentActorKind Kind { get; }
    string? Subject { get; }
    Guid? PartnerAccountId { get; }
    IReadOnlySet<string> Roles { get; }
    IReadOnlySet<string> Scopes { get; }
    Guid? SupportGrantId { get; }
    Guid? RegistrationChallengeId => null;
    Guid? OperatorAccountId => null;
    OperatorAccountStatus? OperatorStatus => null;
}

public sealed record CurrentActorProfile(
    Guid OperatorAccountId,
    OperatorAccountStatus OperatorStatus,
    IReadOnlySet<string> Roles,
    Guid? PartnerAccountId,
    Guid? SupportGrantId);

public interface ICurrentActorEnricher
{
    Task<CurrentActorProfile> EnrichHumanAsync(
        string subject,
        Guid? requestedSupportGrantId,
        CancellationToken cancellationToken);
}

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

public static class RequestContextKeys
{
    public const string CorrelationId = "ControlPlaneCorrelationId";
    public const string CurrentActorKind = "ControlPlaneCurrentActorKind";
    public const string CurrentActorProfile = "ControlPlaneCurrentActorProfile";
}

public interface IRequestContext
{
    string CorrelationId { get; }
}

public interface IUuidGenerator
{
    Guid New();
}
