// ABOUTME: Builds a deterministic bounded NDJSON export of attributed operational evidence.
// ABOUTME: Emits only an explicit metadata allowlist and never exports provider secrets or Event business data.

using System.Text;
using System.Text.Json;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Evidence;
using FluentValidation;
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

public sealed record OperationalEvidenceExportView(
    IReadOnlyList<byte[]> Lines,
    int RecordCount,
    int ByteCount,
    bool IsTruncated);

public sealed class ExportOperationalEvidenceQueryHandler(
    IPartnerAccountRepository partners,
    IAuditEntryRepository auditEntries,
    ICommercialAttributionRepository commercialAttributions)
    : IRequestHandler<ExportOperationalEvidenceQuery, CommandResult<OperationalEvidenceExportView>>
{
    private const int MaximumExportCount = 1_000;
    private const int MaximumExportBytes = 1_048_576;
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
    private static readonly HashSet<string> AllowedMetadataKeys = new(StringComparer.Ordinal)
    {
        "partnerAccountId",
        "customerAccountId",
        "deploymentId",
        "managedEventInstanceId",
        "operationId",
        "status",
        "state",
        "errorCode",
        "failureKind",
        "revision",
        "fulfillmentMode",
        "serviceOwnership",
        "drifted",
        "indeterminate",
        "snapshotId",
        "snapshotReused",
        "resourceCount",
        "outcome"
    };

    public async Task<CommandResult<OperationalEvidenceExportView>> Handle(
        ExportOperationalEvidenceQuery request,
        CancellationToken cancellationToken)
    {
        await new ExportOperationalEvidenceQueryValidator().ValidateAndThrowAsync(request, cancellationToken);
        var partner = await partners.GetActiveAsync(cancellationToken);
        if (partner is null)
        {
            return CommandResult<OperationalEvidenceExportView>.Failed(new ApplicationError(
                "partner_not_bootstrapped",
                ApplicationErrorCategory.NotFound,
                "This Control Plane does not have an active partner account."));
        }

        var requestedCount = Math.Min(request.MaximumCount, MaximumExportCount);
        var auditSource = await LoadAuditEntriesAsync(
            request,
            partner.Id,
            requestedCount,
            cancellationToken);
        var includeCommercial = request.ResourceType is null
            || string.Equals(request.ResourceType, "commercial-attribution", StringComparison.Ordinal);
        var commercialId = Guid.TryParse(request.ResourceId, out var parsedCommercialId)
            ? parsedCommercialId
            : (Guid?)null;
        var includeCommercialResource = request.ResourceId is null || commercialId is not null;
        var commercialSource = includeCommercial && includeCommercialResource
            ? await LoadCommercialAttributionsAsync(
                request,
                partner.Id,
                commercialId,
                requestedCount,
                cancellationToken)
            : new ExportSource<CommercialAttributionEntry>([], 0);

        var records = auditSource.Items.Select(ToRecord)
            .Concat(commercialSource.Items.Select(ToRecord))
            .OrderBy(record => record.OccurredAt)
            .ThenBy(record => record.RecordType, StringComparer.Ordinal)
            .ThenBy(record => record.Id)
            .Take(requestedCount)
            .ToArray();

        var lines = new List<byte[]>(records.Length);
        var byteCount = 0;
        var byteTruncated = false;
        foreach (var record in records)
        {
            var json = JsonSerializer.Serialize(record, SerializerOptions);
            var line = Encoding.UTF8.GetBytes(json + "\n");
            if (byteCount + line.Length > MaximumExportBytes)
            {
                byteTruncated = true;
                break;
            }

            lines.Add(line);
            byteCount += line.Length;
        }

        var countTruncated = auditSource.TotalCount + commercialSource.TotalCount > lines.Count;
        return CommandResult<OperationalEvidenceExportView>.Succeeded(new(
            lines,
            lines.Count,
            byteCount,
            byteTruncated || countTruncated));
    }

    private async Task<ExportSource<AuditEntry>> LoadAuditEntriesAsync(
        ExportOperationalEvidenceQuery request,
        Guid partnerAccountId,
        int maximumCount,
        CancellationToken cancellationToken)
    {
        var items = new List<AuditEntry>(maximumCount);
        var pageSize = Math.Min(PageRequest.MaximumPageSize, maximumCount);
        long totalCount = 0;
        for (var pageNumber = 1; items.Count < maximumCount; pageNumber++)
        {
            var page = await auditEntries.ListAsync(
                new QuerySpecification<AuditEntry>(
                    entry => entry.PartnerAccountId == partnerAccountId
                        && entry.OccurredAt >= request.From
                        && entry.OccurredAt <= request.To
                        && (request.CustomerAccountId == null
                            || entry.CustomerAccountId == request.CustomerAccountId)
                        && (request.DeploymentId == null || entry.DeploymentId == request.DeploymentId)
                        && (request.ResourceType == null || entry.ResourceType == request.ResourceType)
                        && (request.ResourceId == null || entry.ResourceId == request.ResourceId),
                    [new(entry => entry.OccurredAt), new(entry => entry.Id)],
                    new PageRequest(pageNumber, pageSize)),
                cancellationToken);
            totalCount = page.TotalCount;
            items.AddRange(page.Items.Take(maximumCount - items.Count));
            if (page.Items.Count == 0 || items.Count >= totalCount)
            {
                break;
            }
        }

        return new(items, totalCount);
    }

    private async Task<ExportSource<CommercialAttributionEntry>> LoadCommercialAttributionsAsync(
        ExportOperationalEvidenceQuery request,
        Guid partnerAccountId,
        Guid? commercialAttributionId,
        int maximumCount,
        CancellationToken cancellationToken)
    {
        var items = new List<CommercialAttributionEntry>(maximumCount);
        var pageSize = Math.Min(PageRequest.MaximumPageSize, maximumCount);
        long totalCount = 0;
        for (var pageNumber = 1; items.Count < maximumCount; pageNumber++)
        {
            var page = await commercialAttributions.ListAsync(
                new QuerySpecification<CommercialAttributionEntry>(
                    entry => entry.PartnerAccountId == partnerAccountId
                        && entry.RecordedAt >= request.From
                        && entry.RecordedAt <= request.To
                        && (request.CustomerAccountId == null
                            || entry.CustomerAccountId == request.CustomerAccountId)
                        && (request.DeploymentId == null || entry.DeploymentId == request.DeploymentId)
                        && (commercialAttributionId == null || entry.Id == commercialAttributionId),
                    [new(entry => entry.RecordedAt), new(entry => entry.Id)],
                    new PageRequest(pageNumber, pageSize)),
                cancellationToken);
            totalCount = page.TotalCount;
            items.AddRange(page.Items.Take(maximumCount - items.Count));
            if (page.Items.Count == 0 || items.Count >= totalCount)
            {
                break;
            }
        }

        return new(items, totalCount);
    }

    private static OperationalEvidenceRecord ToRecord(AuditEntry entry) =>
        new(
            "audit",
            entry.Id,
            entry.PartnerAccountId,
            entry.CustomerAccountId,
            entry.DeploymentId,
            entry.OccurredAt,
            entry.ActorKind.ToString(),
            entry.ActorId,
            entry.Action,
            entry.Outcome.ToString(),
            entry.ResourceType,
            entry.ResourceId,
            entry.CorrelationId,
            null,
            null,
            AllowlistedMetadata(entry.Metadata));

    private static OperationalEvidenceRecord ToRecord(CommercialAttributionEntry entry) =>
        new(
            "commercial-attribution",
            entry.Id,
            entry.PartnerAccountId,
            entry.CustomerAccountId,
            entry.DeploymentId,
            entry.RecordedAt,
            AuditActorKind.Service.ToString(),
            "control-plane",
            entry.EvidenceType,
            AuditOutcome.Succeeded.ToString(),
            "commercial-attribution",
            entry.Id.ToString("D"),
            entry.CorrelationId,
            entry.FactKey,
            entry.AttributionReference,
            AllowlistedMetadata(entry.Metadata));

    private static IReadOnlyDictionary<string, string> AllowlistedMetadata(
        IReadOnlyDictionary<string, string> metadata) =>
        metadata
            .Where(pair => AllowedMetadataKeys.Contains(pair.Key))
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

    private sealed record OperationalEvidenceRecord(
        string RecordType,
        Guid Id,
        Guid PartnerAccountId,
        Guid? CustomerAccountId,
        Guid? DeploymentId,
        DateTimeOffset OccurredAt,
        string ActorKind,
        string ActorId,
        string Action,
        string Outcome,
        string ResourceType,
        string ResourceId,
        string CorrelationId,
        string? FactKey,
        string? AttributionReference,
        IReadOnlyDictionary<string, string> Metadata);

    private sealed record ExportSource<T>(IReadOnlyList<T> Items, long TotalCount);
}

internal sealed class ExportOperationalEvidenceQueryValidator
    : AbstractValidator<ExportOperationalEvidenceQuery>
{
    public ExportOperationalEvidenceQueryValidator()
    {
        RuleFor(request => request.From).LessThanOrEqualTo(request => request.To);
        RuleFor(request => request.To - request.From).LessThanOrEqualTo(TimeSpan.FromDays(366));
        RuleFor(request => request.CustomerAccountId)
            .Must(value => value is null || value.Value.Version == 7);
        RuleFor(request => request.DeploymentId)
            .Must(value => value is null || value.Value.Version == 7);
        RuleFor(request => request.ResourceType).MaximumLength(100);
        RuleFor(request => request.ResourceId).MaximumLength(200);
        RuleFor(request => request.MaximumCount).InclusiveBetween(1, 1_000);
    }
}
