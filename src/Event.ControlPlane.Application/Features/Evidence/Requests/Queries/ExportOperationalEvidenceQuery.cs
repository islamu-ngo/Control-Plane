// ABOUTME: Defines the authorized request for a bounded operational evidence export.
// ABOUTME: Preserves all time, resource, customer, deployment, and count filters.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using MediatR;

namespace Event.ControlPlane.Application.Features.Evidence;

public sealed record ExportOperationalEvidenceQuery(
    DateTimeOffset From,
    DateTimeOffset To,
    Guid? CustomerAccountId,
    Guid? DeploymentId,
    string? ResourceType,
    string? ResourceId,
    int MaximumCount)
    : IRequest<CommandResult<OperationalEvidenceExportView>>, IAuthorizedRequest;
