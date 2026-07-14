// ABOUTME: Creates, refreshes, reads, and approves deterministic Event deployment preview revisions.
// ABOUTME: Reads Coolify through bounded discovery only and commits typed drafts without provider mutation.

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

public sealed class EventDeploymentPreviewCommandHandler(
    ActivePartnerDeploymentAccess access,
    IEventDeploymentRepository deployments,
    IEventDeploymentRevisionRepository revisions,
    ICoolifyClient coolifyClient,
    DeploymentSpecificationCanonicalizer canonicalizer,
    EventDeploymentPreviewBuilder previewBuilder,
    IUnitOfWork unitOfWork,
    IUuidGenerator uuidGenerator,
    IClock clock,
    ICurrentActor currentActor,
    IRequestContext requestContext,
    IAuditWriter auditWriter)
    : IRequestHandler<CreateEventDeploymentPreviewCommand, CommandResult<EventDeploymentPreviewResult>>,
      IRequestHandler<UpdateEventDeploymentPreviewCommand, CommandResult<EventDeploymentPreviewResult>>
{
    public async Task<CommandResult<EventDeploymentPreviewResult>> Handle(
        CreateEventDeploymentPreviewCommand request,
        CancellationToken cancellationToken)
    {
        await new CreateEventDeploymentPreviewCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var specification = CreateSpecification(request.Specification!);
        if (!specification.IsSuccess)
        {
            return Failed(specification.Error!);
        }

        var context = await access.GetCreateContextAsync(
            request.CustomerAccountId,
            request.InfrastructureConnectionId,
            cancellationToken);
        if (!context.IsSuccess)
        {
            return Failed(context.Error!);
        }

        var deploymentId = uuidGenerator.New();
        var canonical = await BuildPreviewAsync(
            deploymentId,
            specification.Value!,
            context.Value!.Connection,
            cancellationToken);
        if (!canonical.IsSuccess)
        {
            return Failed(canonical.Error!);
        }

        var now = clock.UtcNow;
        var deployment = EventDeployment.Create(
            deploymentId,
            request.CustomerAccountId,
            request.InfrastructureConnectionId,
            request.DisplayName,
            specification.Value!,
            now);
        var revision = CreateRevision(deploymentId, 1, canonical.Value!, now);
        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                await deployments.AddAsync(deployment, transactionCancellationToken);
                await revisions.AddAsync(revision, transactionCancellationToken);
                await auditWriter.AppendAsync(
                    CreateAudit(
                        "event-deployment.preview-created",
                        deploymentId,
                        revision,
                        now),
                    transactionCancellationToken);
            },
            cancellationToken);
        return Succeeded(deployment, revision, canonical.Value!.Document);
    }

    public async Task<CommandResult<EventDeploymentPreviewResult>> Handle(
        UpdateEventDeploymentPreviewCommand request,
        CancellationToken cancellationToken)
    {
        await new UpdateEventDeploymentPreviewCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var specification = CreateSpecification(request.Specification!);
        if (!specification.IsSuccess)
        {
            return Failed(specification.Error!);
        }

        var context = await access.GetDeploymentContextAsync(request.DeploymentId, cancellationToken);
        if (!context.IsSuccess)
        {
            return Failed(context.Error!);
        }

        if (context.Value!.Deployment.Status == EventDeploymentStatus.Archived)
        {
            return Failed(new ApplicationError(
                "deployment_archived",
                ApplicationErrorCategory.Conflict,
                "An archived deployment cannot be previewed."));
        }

        var discoverableError = ActivePartnerDeploymentAccess.EnsureDiscoverable(
            context.Value.Connection);
        if (discoverableError is not null)
        {
            return Failed(discoverableError);
        }

        var latest = await revisions.GetLatestAsync(request.DeploymentId, cancellationToken);
        var revisionNumber = checked((latest?.Revision ?? 0) + 1);
        var canonical = await BuildPreviewAsync(
            request.DeploymentId,
            specification.Value!,
            context.Value.Connection,
            cancellationToken);
        if (!canonical.IsSuccess)
        {
            return Failed(canonical.Error!);
        }

        var now = clock.UtcNow;
        var revision = CreateRevision(
            request.DeploymentId,
            revisionNumber,
            canonical.Value!,
            now);
        await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                context.Value.Deployment.UpdateDesiredState(specification.Value!, now);
                await revisions.AddAsync(revision, transactionCancellationToken);
                await auditWriter.AppendAsync(
                    CreateAudit(
                        "event-deployment.preview-updated",
                        request.DeploymentId,
                        revision,
                        now),
                    transactionCancellationToken);
            },
            cancellationToken);
        return Succeeded(context.Value.Deployment, revision, canonical.Value!.Document);
    }

    private async Task<CommandResult<CanonicalDeploymentPreview>> BuildPreviewAsync(
        Guid deploymentId,
        EventDeploymentSpecification specification,
        InfrastructureConnection connection,
        CancellationToken cancellationToken)
    {
        var observation = await ReadObservationAsync(connection, specification, cancellationToken);
        if (!observation.IsSuccess)
        {
            return CommandResult<CanonicalDeploymentPreview>.Failed(observation.Error!);
        }

        var (specificationJson, specificationHash) =
            canonicalizer.CanonicalizeSpecification(specification);
        var document = previewBuilder.Build(
            deploymentId,
            specification,
            specificationHash,
            observation.Value!);
        var (previewJson, previewHash) = canonicalizer.CanonicalizePreview(document);
        return CommandResult<CanonicalDeploymentPreview>.Succeeded(new(
            document,
            specificationJson,
            specificationHash,
            previewJson,
            previewHash));
    }

    private async Task<CommandResult<CoolifyDeploymentObservation>> ReadObservationAsync(
        InfrastructureConnection connection,
        EventDeploymentSpecification specification,
        CancellationToken cancellationToken)
    {
        var credential = new ConnectorCredentialReference(connection.CredentialReference);
        var serversTask = coolifyClient.ListServersAsync(
            connection.Endpoint,
            credential,
            cancellationToken);
        var projectsTask = coolifyClient.ListProjectsAsync(
            connection.Endpoint,
            credential,
            cancellationToken);
        var servicesTask = coolifyClient.ListServicesAsync(
            connection.Endpoint,
            credential,
            cancellationToken);
        await Task.WhenAll(serversTask, projectsTask, servicesTask);
        var servers = await serversTask;
        var projects = await projectsTask;
        var services = await servicesTask;
        if (!servers.IsSuccess)
        {
            return ObservationFailed(servers.Error!);
        }

        if (!projects.IsSuccess)
        {
            return ObservationFailed(projects.Error!);
        }

        if (!services.IsSuccess)
        {
            return ObservationFailed(services.Error!);
        }

        IReadOnlyList<CoolifyEnvironmentSummary> environments = [];
        if (specification.InfrastructurePlacement == InfrastructurePlacement.ExistingManagedResources
            && projects.Value!.Any(project => string.Equals(
                project.Uuid,
                specification.ExistingProjectUuid,
                StringComparison.Ordinal)))
        {
            var environmentResult = await coolifyClient.ListEnvironmentsAsync(
                connection.Endpoint,
                specification.ExistingProjectUuid!,
                credential,
                cancellationToken);
            if (!environmentResult.IsSuccess)
            {
                return ObservationFailed(environmentResult.Error!);
            }

            environments = environmentResult.Value!;
        }

        return CommandResult<CoolifyDeploymentObservation>.Succeeded(new(
            servers.Value!,
            projects.Value!,
            environments,
            services.Value!));
    }

    private EventDeploymentRevision CreateRevision(
        Guid deploymentId,
        long revision,
        CanonicalDeploymentPreview canonical,
        DateTimeOffset createdAt) =>
        EventDeploymentRevision.CreateDraft(
            uuidGenerator.New(),
            deploymentId,
            revision,
            canonical.SpecificationJson,
            canonical.SpecificationHash,
            canonical.PreviewJson,
            canonical.PreviewHash,
            canonical.Document.HasBlockedSteps,
            createdAt);

    private static CommandResult<EventDeploymentSpecification> CreateSpecification(
        EventDeploymentSpecificationInput input)
    {
        if (input is null || input.Secrets is null)
        {
            return InvalidSpecification();
        }

        try
        {
            if (input.SchemaVersion != EventDeploymentSpecification.CurrentSchemaVersion)
            {
                return InvalidSpecification();
            }

            var specification = EventDeploymentSpecification.Create(
                input.EventDeploymentMode,
                input.InfrastructurePlacement,
                input.ReleaseChannel,
                input.EventVersion,
                EventDomainSettings.Create(
                    input.PublicBaseUri,
                    input.TenantHostname,
                    input.AdminHostname),
                input.TargetServerUuid,
                input.ExistingProjectUuid,
                input.ResourceProfile,
                EventIdentitySettings.Create(
                    input.KeycloakMode,
                    input.ExternalKeycloakEndpoint,
                    input.ExternalKeycloakRealm),
                EventStorageSettings.Create(input.StorageMode, input.ExternalStorageEndpoint),
                EventEmailSettings.Create(input.EmailMode, input.SmtpHost, input.SmtpPort),
                input.BackupProfile,
                EventSecretReferences.Create(
                    input.Secrets.DatabaseCredentials,
                    input.Secrets.SetupToken,
                    input.Secrets.KeycloakClientSecret,
                    input.Secrets.KeycloakAdmin,
                    input.Secrets.KeycloakDatabase,
                    input.Secrets.ObjectStorage,
                    input.Secrets.Smtp,
                    input.Secrets.Redis));
            return CommandResult<EventDeploymentSpecification>.Succeeded(specification);
        }
        catch (ArgumentException)
        {
            return InvalidSpecification();
        }
    }

    private static CommandResult<EventDeploymentSpecification> InvalidSpecification() =>
        CommandResult<EventDeploymentSpecification>.Failed(new ApplicationError(
            "event_deployment_specification_invalid",
            ApplicationErrorCategory.Validation,
            "The Event deployment specification contains an invalid or unsupported value."));

    private AuditEntry CreateAudit(
        string action,
        Guid deploymentId,
        EventDeploymentRevision revision,
        DateTimeOffset occurredAt) =>
        AuditEntry.Create(
            uuidGenerator.New(),
            AuditActorKind.HumanOperator,
            currentActor.Subject!,
            action,
            "event-deployment",
            deploymentId.ToString("D"),
            AuditOutcome.Succeeded,
            requestContext.CorrelationId,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["revision"] = revision.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["specificationHash"] = revision.SpecificationHash,
                ["previewHash"] = revision.PreviewHash,
                ["hasBlockedSteps"] = revision.HasBlockedSteps ? "true" : "false"
            },
            occurredAt);

    private static CommandResult<CoolifyDeploymentObservation> ObservationFailed(
        ApplicationError error) =>
        CommandResult<CoolifyDeploymentObservation>.Failed(error);

    private static CommandResult<EventDeploymentPreviewResult> Failed(ApplicationError error) =>
        CommandResult<EventDeploymentPreviewResult>.Failed(error);

    private static CommandResult<EventDeploymentPreviewResult> Succeeded(
        EventDeployment deployment,
        EventDeploymentRevision revision,
        DeploymentPreviewDocument document) =>
        CommandResult<EventDeploymentPreviewResult>.Succeeded(new(
            EventDeploymentView.From(deployment),
            DeploymentRevisionView.From(revision, document)));
}

public sealed class EventDeploymentRevisionCommandHandler(
    ActivePartnerDeploymentAccess access,
    IEventDeploymentRevisionRepository revisions,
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

        var revision = await revisions.GetAsync(
            request.DeploymentId,
            request.Revision,
            cancellationToken);
        var latest = await revisions.GetLatestAsync(request.DeploymentId, cancellationToken);
        if (revision is null || latest?.Id != revision.Id)
        {
            return RevisionFailed(new ApplicationError(
                "deployment_revision_not_current",
                ApplicationErrorCategory.Conflict,
                "Only the current deployment preview revision can be approved."));
        }

        var (_, currentSpecificationHash) = canonicalizer.CanonicalizeSpecification(
            context.Value!.Deployment.DesiredState);
        if (!string.Equals(currentSpecificationHash, request.SpecificationHash, StringComparison.Ordinal))
        {
            return RevisionFailed(new ApplicationError(
                "deployment_specification_changed",
                ApplicationErrorCategory.Conflict,
                "The deployment specification changed after this preview."));
        }

        if (revision.Status == EventDeploymentRevisionStatus.Approved)
        {
            return string.Equals(revision.SpecificationHash, request.SpecificationHash, StringComparison.Ordinal)
                && string.Equals(revision.PreviewHash, request.PreviewHash, StringComparison.Ordinal)
                ? CommandResult<EventDeploymentRevisionView>.Succeeded(
                    DeploymentRevisionView.From(
                        revision,
                        canonicalizer.ReadPreview(revision.PreviewJson),
                        ActivePartnerDeploymentAccess.CanProvision(
                            context.Value.Connection,
                            context.Value.Deployment.DesiredState)))
                : RevisionFailed(new ApplicationError(
                    "deployment_preview_hash_mismatch",
                    ApplicationErrorCategory.Conflict,
                    "The approval hashes do not match the deployment preview."));
        }

        try
        {
            await unitOfWork.ExecuteInTransactionAsync(
                transactionCancellationToken =>
                {
                    revision.Approve(
                        request.SpecificationHash,
                        request.PreviewHash,
                        clock.UtcNow);
                    return auditWriter.AppendAsync(
                        AuditEntry.Create(
                            uuidGenerator.New(),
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
                            clock.UtcNow),
                        transactionCancellationToken);
                },
                cancellationToken);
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

        return CommandResult<EventDeploymentRevisionView>.Succeeded(
            DeploymentRevisionView.From(
                revision,
                canonicalizer.ReadPreview(revision.PreviewJson),
                ActivePartnerDeploymentAccess.CanProvision(
                    context.Value.Connection,
                    context.Value.Deployment.DesiredState)));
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
}

internal static class DeploymentRevisionView
{
    public static EventDeploymentRevisionView From(
        EventDeploymentRevision revision,
        DeploymentPreviewDocument preview,
        bool canProvision = false) =>
        new(
            revision.Id,
            revision.DeploymentId,
            revision.Revision,
            revision.Status,
            revision.SpecificationHash,
            revision.PreviewHash,
            revision.HasBlockedSteps,
            canProvision,
            preview,
            revision.CreatedAt,
            revision.ApprovedAt);
}
