// ABOUTME: Approves and reads partner-owned Event deployment revisions through MediatR.
// ABOUTME: Preserves manual validation, hash checks, authorization metadata, and audit writes.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Infrastructure;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.Deployments;
public sealed class EventDeploymentRevisionCommandHandler(
    ActivePartnerDeploymentAccess access,
    IEventDeploymentRepository deployments,
    IEventDeploymentRevisionRepository revisions,
    IInfrastructureConnectionRepository infrastructureConnections,
    DeploymentSpecificationCanonicalizer canonicalizer,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentActor currentActor,
    IRequestContext requestContext,
    IAuditWriter auditWriter,
    IUuidGenerator uuidGenerator)
    : IRequestHandler<ApproveEventDeploymentRevisionCommand, CommandResult<EventDeploymentRevisionView>>,
      IRequestHandler<GetEventDeploymentQuery, CommandResult<EventDeploymentView>>,
      IRequestHandler<GetEventDeploymentRevisionQuery, CommandResult<EventDeploymentRevisionView>>,
      IRequestHandler<GetLatestEventDeploymentRevisionQuery, CommandResult<EventDeploymentRevisionView>>
{
    public async Task<CommandResult<EventDeploymentRevisionView>> Handle(
        ApproveEventDeploymentRevisionCommand request,
        CancellationToken cancellationToken)
    {
        await new ApproveEventDeploymentRevisionCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var context = await access.GetDeploymentContextAsync(request.DeploymentId, cancellationToken);
        if (!context.IsSuccess)
        {
            return RevisionFailed(context.Error!);
        }

        var auditEntryId = uuidGenerator.New();
        var approvedAt = clock.UtcNow;
        return await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                await deployments.AcquireMutationLockAsync(
                    request.DeploymentId,
                    transactionCancellationToken);
                var deployment = await deployments.ReloadAsync(
                    request.DeploymentId,
                    transactionCancellationToken);
                var revision = await revisions.ReloadAsync(
                    request.DeploymentId,
                    request.Revision,
                    transactionCancellationToken);
                var latest = await revisions.GetLatestAsync(
                    request.DeploymentId,
                    transactionCancellationToken);
                if (deployment is null || revision is null || latest?.Id != revision.Id)
                {
                    return RevisionFailed(new ApplicationError(
                        "deployment_revision_not_current",
                        ApplicationErrorCategory.Conflict,
                        "Only the current deployment preview revision can be approved."));
                }

                var (_, currentSpecificationHash) = canonicalizer.CanonicalizeSpecification(
                    deployment.DesiredState);
                if (!string.Equals(
                        currentSpecificationHash,
                        request.SpecificationHash,
                        StringComparison.Ordinal))
                {
                    return RevisionFailed(new ApplicationError(
                        "deployment_specification_changed",
                        ApplicationErrorCategory.Conflict,
                        "The deployment specification changed after this preview."));
                }

                var connection = await infrastructureConnections.ReloadAsync(
                    deployment.InfrastructureConnectionId,
                    transactionCancellationToken);
                if (connection is null)
                {
                    return RevisionFailed(new ApplicationError(
                        "deployment_not_found",
                        ApplicationErrorCategory.NotFound,
                        "The Event deployment was not found."));
                }

                if (revision.Status == EventDeploymentRevisionStatus.Approved)
                {
                    return string.Equals(
                            revision.SpecificationHash,
                            request.SpecificationHash,
                            StringComparison.Ordinal)
                        && string.Equals(
                            revision.PreviewHash,
                            request.PreviewHash,
                            StringComparison.Ordinal)
                        ? Succeeded(revision, deployment, connection)
                        : RevisionFailed(new ApplicationError(
                            "deployment_preview_hash_mismatch",
                            ApplicationErrorCategory.Conflict,
                            "The approval hashes do not match the deployment preview."));
                }

                try
                {
                    revision.Approve(
                        request.SpecificationHash,
                        request.PreviewHash,
                        approvedAt);
                }
                catch (InvalidOperationException)
                {
                    return RevisionFailed(new ApplicationError(
                        revision.HasBlockedSteps
                            ? "deployment_preview_blocked"
                            : "deployment_preview_hash_mismatch",
                        ApplicationErrorCategory.Conflict,
                        revision.HasBlockedSteps
                            ? "Resolve every blocked preview step before approval."
                            : "The approval hashes do not match the deployment preview."));
                }

                await auditWriter.AppendAsync(
                    AuditEntry.Create(
                        auditEntryId,
                        AuditActorKind.HumanOperator,
                        currentActor.Subject!,
                        "event-deployment.preview-approved",
                        "event-deployment",
                        request.DeploymentId.ToString("D"),
                        AuditOutcome.Succeeded,
                        requestContext.CorrelationId,
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["revision"] = revision.Revision.ToString(
                                System.Globalization.CultureInfo.InvariantCulture),
                            ["specificationHash"] = revision.SpecificationHash,
                            ["previewHash"] = revision.PreviewHash
                        },
                        approvedAt),
                    transactionCancellationToken);
                return Succeeded(revision, deployment, connection);
            },
            cancellationToken);
    }

    public async Task<CommandResult<EventDeploymentView>> Handle(
        GetEventDeploymentQuery request,
        CancellationToken cancellationToken)
    {
        await new DeploymentIdValidator<GetEventDeploymentQuery>(value => value.DeploymentId)
            .ValidateAndThrowAsync(request, cancellationToken);
        var context = await access.GetDeploymentContextAsync(request.DeploymentId, cancellationToken);
        return context.IsSuccess
            ? CommandResult<EventDeploymentView>.Succeeded(
                EventDeploymentView.From(context.Value!.Deployment))
            : CommandResult<EventDeploymentView>.Failed(context.Error!);
    }

    public async Task<CommandResult<EventDeploymentRevisionView>> Handle(
        GetEventDeploymentRevisionQuery request,
        CancellationToken cancellationToken)
    {
        await new GetEventDeploymentRevisionQueryValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var context = await access.GetDeploymentContextAsync(request.DeploymentId, cancellationToken);
        if (!context.IsSuccess)
        {
            return RevisionFailed(context.Error!);
        }

        var revision = await revisions.GetAsync(
            request.DeploymentId,
            request.Revision,
            cancellationToken);
        return revision is null
            ? RevisionFailed(new ApplicationError(
                "deployment_revision_not_found",
                ApplicationErrorCategory.NotFound,
                "The deployment preview revision was not found."))
            : CommandResult<EventDeploymentRevisionView>.Succeeded(
                DeploymentRevisionView.From(
                    revision,
                    canonicalizer.ReadPreview(revision.PreviewJson),
                    ActivePartnerDeploymentAccess.CanProvision(
                        context.Value!.Connection,
                        context.Value.Deployment.DesiredState)));
    }

    public async Task<CommandResult<EventDeploymentRevisionView>> Handle(
        GetLatestEventDeploymentRevisionQuery request,
        CancellationToken cancellationToken)
    {
        await new DeploymentIdValidator<GetLatestEventDeploymentRevisionQuery>(
                value => value.DeploymentId)
            .ValidateAndThrowAsync(request, cancellationToken);
        var context = await access.GetDeploymentContextAsync(request.DeploymentId, cancellationToken);
        if (!context.IsSuccess)
        {
            return RevisionFailed(context.Error!);
        }

        var revision = await revisions.GetLatestAsync(request.DeploymentId, cancellationToken);
        return revision is null
            ? RevisionFailed(new ApplicationError(
                "deployment_revision_not_found",
                ApplicationErrorCategory.NotFound,
                "The deployment preview revision was not found."))
            : CommandResult<EventDeploymentRevisionView>.Succeeded(
                DeploymentRevisionView.From(
                    revision,
                    canonicalizer.ReadPreview(revision.PreviewJson),
                    ActivePartnerDeploymentAccess.CanProvision(
                        context.Value!.Connection,
                        context.Value.Deployment.DesiredState)));
    }

    private static CommandResult<EventDeploymentRevisionView> RevisionFailed(ApplicationError error) =>
        CommandResult<EventDeploymentRevisionView>.Failed(error);

    private CommandResult<EventDeploymentRevisionView> Succeeded(
        EventDeploymentRevision revision,
        EventDeployment deployment,
        InfrastructureConnection connection) =>
        CommandResult<EventDeploymentRevisionView>.Succeeded(
            DeploymentRevisionView.From(
                revision,
                canonicalizer.ReadPreview(revision.PreviewJson),
                ActivePartnerDeploymentAccess.CanProvision(connection, deployment.DesiredState)));
}
