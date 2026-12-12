// ABOUTME: Appends bounded support-grant audit metadata through the existing audit port.
// ABOUTME: Preserves actor, resource, outcome, correlation, and optional action evidence.

using ControlPlane.Application.Abstractions;
using ControlPlane.Application.Persistence;
using ControlPlane.Domain.Evidence;
using ControlPlane.Domain.Support;

namespace ControlPlane.Application.Features.Support;

internal static class SupportGrantAudit
{
    public static Task AppendAsync(
        IAuditWriter auditWriter,
        IUuidGenerator uuidGenerator,
        IRequestContext requestContext,
        string actorId,
        SupportGrant grant,
        string action,
        AuditOutcome outcome,
        SupportGrantAction? grantAction,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["customerAccountId"] = grant.CustomerAccountId.ToString("D"),
            ["managedEventInstanceId"] = grant.ManagedEventInstanceId.ToString("D"),
            ["status"] = grant.Status.ToString()
        };
        if (grantAction is { } allowedAction)
        {
            metadata["supportAction"] = allowedAction.ToString();
        }

        return auditWriter.AppendAsync(
            AuditEntry.Create(
                uuidGenerator.New(),
                AuditActorKind.HumanOperator,
                actorId,
                action,
                "support-grant",
                grant.Id.ToString("D"),
                outcome,
                requestContext.CorrelationId,
                metadata,
                occurredAt),
            cancellationToken);
    }
}
