// ABOUTME: Reconciles the allowlisted Coolify project, environment, owned Event stack, configuration, and start steps.
// ABOUTME: Adopts only explicit shared resources or identities proven by a prior ambiguous create attempt.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Operations;

namespace Event.ControlPlane.Application.Features.Operations;

public sealed partial class ProvisioningOperationProcessor
{
    private Task<StepOutcome> ExecuteStepAsync(
        ProvisioningOperation operation,
        ProvisioningContext context,
        CancellationToken cancellationToken) =>
        operation.CurrentStep switch
        {
            ProvisioningOperationSteps.ReconcileProject =>
                ReconcileProjectAsync(operation, context, cancellationToken),
            ProvisioningOperationSteps.ReconcileEnvironment =>
                ReconcileEnvironmentAsync(operation, context, cancellationToken),
            ProvisioningOperationSteps.ReconcileEventStack =>
                ReconcileEventStackAsync(operation, context, cancellationToken),
            ProvisioningOperationSteps.ConfigureEventStack =>
                ConfigureEventStackAsync(operation, context, cancellationToken),
            ProvisioningOperationSteps.StartEventStack =>
                StartEventStackAsync(operation, context, cancellationToken),
            ProvisioningOperationSteps.ReconcileObservedState =>
                ReconcileObservedStateAsync(operation, context, cancellationToken),
            _ => Task.FromResult(StepOutcome.Failed(new ApplicationError(
                "operation_step_unknown",
                ApplicationErrorCategory.Unexpected,
                "The provisioning operation contains an unknown step.")))
        };

    private async Task<StepOutcome> ReconcileProjectAsync(
        ProvisioningOperation operation,
        ProvisioningContext context,
        CancellationToken cancellationToken)
    {
        var project = await resources.GetAsync(
            RequiredDeploymentId(operation),
            DeploymentProviderResourceKind.Project,
            context.ResourcePrefix,
            cancellationToken);
        var listed = await coolifyClient.ListProjectsAsync(
            context.Connection.Endpoint,
            Credential(context),
            cancellationToken);
        if (!listed.IsSuccess)
        {
            return StepOutcome.Failed(listed.Error!);
        }

        if (context.Deployment.DesiredState.InfrastructurePlacement
            == InfrastructurePlacement.ExistingManagedResources)
        {
            var expectedUuid = context.Deployment.DesiredState.ExistingProjectUuid!;
            var matches = listed.Value!
                .Where(value => string.Equals(value.Uuid, expectedUuid, StringComparison.Ordinal))
                .ToArray();
            if (matches.Length != 1 || project is not null && project.ExternalReference != expectedUuid)
            {
                return ProviderConflict(
                    "existing_project_not_found",
                    "The approved existing Coolify project identity is unavailable.");
            }

            return StepOutcome.Succeeded(
                ProvisioningOperationSteps.ReconcileEnvironment,
                Observation(
                    context,
                    DeploymentProviderResourceKind.Project,
                    context.ResourcePrefix,
                    expectedUuid,
                    ProviderResourceOwnership.PreExisting));
        }

        var nameMatches = listed.Value!
            .Where(value => string.Equals(value.Name, context.ResourcePrefix, StringComparison.Ordinal))
            .ToArray();
        if (project is not null)
        {
            return nameMatches.Length == 1
                && string.Equals(nameMatches[0].Uuid, project.ExternalReference, StringComparison.Ordinal)
                ? StepOutcome.Succeeded(
                    ProvisioningOperationSteps.ReconcileEnvironment,
                    Observation(context, project))
                : ProviderConflict(
                    "owned_project_missing",
                    "The owned Coolify project identity is unavailable.");
        }

        if (nameMatches.Length == 1 && HasPriorAmbiguousCreateAttempt(operation))
        {
            return StepOutcome.Succeeded(
                ProvisioningOperationSteps.ReconcileEnvironment,
                Observation(
                    context,
                    DeploymentProviderResourceKind.Project,
                    context.ResourcePrefix,
                    nameMatches[0].Uuid,
                    ProviderResourceOwnership.CreatedByControlPlane));
        }

        if (nameMatches.Length != 0)
        {
            return ProviderConflict(
                "project_identity_collision",
                "The derived Coolify project name is already in use by an unowned resource.");
        }

        if (HasPriorAmbiguousCreateAttempt(operation))
        {
            return ProviderConflict(
                "project_create_effect_ambiguous",
                "The prior Coolify project create effect is unknown and requires reconciliation.");
        }

        var created = await coolifyClient.CreateProjectAsync(
            context.Connection.Endpoint,
            context.ResourcePrefix,
            Credential(context),
            cancellationToken);
        return created.IsSuccess
            ? StepOutcome.Succeeded(
                ProvisioningOperationSteps.ReconcileEnvironment,
                Observation(
                    context,
                    DeploymentProviderResourceKind.Project,
                    context.ResourcePrefix,
                    created.Value!.Uuid,
                    ProviderResourceOwnership.CreatedByControlPlane),
                created.Value.Uuid)
            : StepOutcome.Failed(created.Error!);
    }

    private async Task<StepOutcome> ReconcileEnvironmentAsync(
        ProvisioningOperation operation,
        ProvisioningContext context,
        CancellationToken cancellationToken)
    {
        var project = await RequiredResourceAsync(
            RequiredDeploymentId(operation),
            DeploymentProviderResourceKind.Project,
            context.ResourcePrefix,
            cancellationToken);
        if (!project.IsSuccess)
        {
            return StepOutcome.Failed(project.Error!);
        }

        var logicalKey = $"{project.Value!.ExternalReference}/production";
        var environment = await resources.GetAsync(
            RequiredDeploymentId(operation),
            DeploymentProviderResourceKind.Environment,
            logicalKey,
            cancellationToken);
        var listed = await coolifyClient.ListEnvironmentsAsync(
            context.Connection.Endpoint,
            project.Value.ExternalReference,
            Credential(context),
            cancellationToken);
        if (!listed.IsSuccess)
        {
            return StepOutcome.Failed(listed.Error!);
        }

        var matches = listed.Value!
            .Where(value => string.Equals(value.Name, "production", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (environment is not null)
        {
            return matches.Length == 1
                && string.Equals(matches[0].Uuid, environment.ExternalReference, StringComparison.Ordinal)
                ? StepOutcome.Succeeded(
                    ProvisioningOperationSteps.ReconcileEventStack,
                    Observation(context, environment))
                : ProviderConflict(
                    "owned_environment_missing",
                    "The recorded Coolify environment identity is unavailable.");
        }

        if (matches.Length == 1
            && (context.Deployment.DesiredState.InfrastructurePlacement
                    == InfrastructurePlacement.ExistingManagedResources
                || HasPriorAmbiguousCreateAttempt(operation)))
        {
            var ownership = context.Deployment.DesiredState.InfrastructurePlacement
                    == InfrastructurePlacement.ExistingManagedResources
                && !HasPriorAmbiguousCreateAttempt(operation)
                ? ProviderResourceOwnership.PreExisting
                : ProviderResourceOwnership.CreatedByControlPlane;
            return StepOutcome.Succeeded(
                ProvisioningOperationSteps.ReconcileEventStack,
                Observation(
                    context,
                    DeploymentProviderResourceKind.Environment,
                    logicalKey,
                    matches[0].Uuid,
                    ownership));
        }

        if (matches.Length != 0)
        {
            return ProviderConflict(
                "environment_identity_collision",
                "The production Coolify environment is ambiguous or unowned.");
        }

        if (HasPriorAmbiguousCreateAttempt(operation))
        {
            return ProviderConflict(
                "environment_create_effect_ambiguous",
                "The prior Coolify environment create effect is unknown and requires reconciliation.");
        }

        var created = await coolifyClient.CreateEnvironmentAsync(
            context.Connection.Endpoint,
            project.Value.ExternalReference,
            "production",
            Credential(context),
            cancellationToken);
        return created.IsSuccess
            ? StepOutcome.Succeeded(
                ProvisioningOperationSteps.ReconcileEventStack,
                Observation(
                    context,
                    DeploymentProviderResourceKind.Environment,
                    logicalKey,
                    created.Value!.Uuid,
                    ProviderResourceOwnership.CreatedByControlPlane),
                created.Value.Uuid)
            : StepOutcome.Failed(created.Error!);
    }

    private async Task<StepOutcome> ReconcileEventStackAsync(
        ProvisioningOperation operation,
        ProvisioningContext context,
        CancellationToken cancellationToken)
    {
        var placement = await LoadPlacementAsync(operation, context, cancellationToken);
        if (!placement.IsSuccess)
        {
            return StepOutcome.Failed(placement.Error!);
        }

        var manifest = await manifestBuilder.BuildAsync(
            context.Deployment.DesiredState,
            context.ResourcePrefix,
            cancellationToken);
        if (!manifest.IsSuccess)
        {
            return StepOutcome.Failed(manifest.Error!);
        }

        var logicalKey = $"{context.ResourcePrefix}-stack";
        var recorded = await resources.GetAsync(
            RequiredDeploymentId(operation),
            DeploymentProviderResourceKind.Service,
            logicalKey,
            cancellationToken);
        var listed = await coolifyClient.ListServicesAsync(
            context.Connection.Endpoint,
            Credential(context),
            cancellationToken);
        if (!listed.IsSuccess)
        {
            return StepOutcome.Failed(listed.Error!);
        }

        var matches = listed.Value!
            .Where(value => string.Equals(value.Name, logicalKey, StringComparison.Ordinal))
            .ToArray();
        var definition = new CoolifyServiceDefinition(
            placement.Value!.Project.ExternalReference,
            placement.Value.Environment.ExternalReference,
            context.Deployment.DesiredState.TargetServerUuid,
            logicalKey,
            $"ISLAMU Event deployment {RequiredDeploymentId(operation):D}",
            manifest.Value!.DockerCompose,
            manifest.Value.Domains);
        if (recorded is not null)
        {
            if (!recorded.CanMutate
                || matches.Length != 1
                || !string.Equals(matches[0].Uuid, recorded.ExternalReference, StringComparison.Ordinal)
                || matches[0].EnvironmentId != placement.Value.EnvironmentId
                || matches[0].ServerId != placement.Value.ServerId)
            {
                return ProviderConflict(
                    "owned_service_identity_mismatch",
                    "The recorded Coolify service identity or placement does not match.");
            }

            if (HasPriorAmbiguousMutationAttempt(operation))
            {
                return ProviderConflict(
                    "service_update_effect_ambiguous",
                    "The prior Coolify service update effect is unknown and requires reconciliation.");
            }

            var updated = await coolifyClient.UpdateServiceAsync(
                context.Connection.Endpoint,
                recorded.ExternalReference,
                definition,
                Credential(context),
                cancellationToken);
            return updated.IsSuccess
                && string.Equals(updated.Value!.Uuid, recorded.ExternalReference, StringComparison.Ordinal)
                ? StepOutcome.Succeeded(
                    ProvisioningOperationSteps.ConfigureEventStack,
                    Observation(context, recorded),
                    recorded.ExternalReference)
                : StepOutcome.Failed(updated.Error ?? InvalidProviderResponse());
        }

        if (matches.Length == 1 && HasPriorAmbiguousCreateAttempt(operation))
        {
            if (matches[0].EnvironmentId != placement.Value.EnvironmentId
                || matches[0].ServerId != placement.Value.ServerId)
            {
                return ProviderConflict(
                    "service_identity_collision",
                    "The Coolify service name belongs to another placement.");
            }

            return StepOutcome.Succeeded(
                ProvisioningOperationSteps.ConfigureEventStack,
                Observation(
                    context,
                    DeploymentProviderResourceKind.Service,
                    logicalKey,
                    matches[0].Uuid,
                    ProviderResourceOwnership.CreatedByControlPlane));
        }

        if (matches.Length != 0)
        {
            return ProviderConflict(
                "service_identity_collision",
                "The Coolify service name is already in use by an unowned resource.");
        }

        if (HasPriorAmbiguousCreateAttempt(operation))
        {
            return ProviderConflict(
                "service_create_effect_ambiguous",
                "The prior Coolify service create effect is unknown and requires reconciliation.");
        }

        var created = await coolifyClient.CreateServiceAsync(
            context.Connection.Endpoint,
            definition,
            Credential(context),
            cancellationToken);
        return created.IsSuccess
            ? StepOutcome.Succeeded(
                ProvisioningOperationSteps.ConfigureEventStack,
                Observation(
                    context,
                    DeploymentProviderResourceKind.Service,
                    logicalKey,
                    created.Value!.Uuid,
                    ProviderResourceOwnership.CreatedByControlPlane),
                created.Value.Uuid)
            : StepOutcome.Failed(created.Error!);
    }

    private async Task<StepOutcome> ConfigureEventStackAsync(
        ProvisioningOperation operation,
        ProvisioningContext context,
        CancellationToken cancellationToken)
    {
        if (HasPriorAmbiguousMutationAttempt(operation))
        {
            return ProviderConflict(
                "service_configuration_effect_ambiguous",
                "The prior Coolify configuration effect is unknown and requires reconciliation.");
        }

        var service = await RequiredOwnedServiceAsync(operation, context, cancellationToken);
        if (!service.IsSuccess)
        {
            return StepOutcome.Failed(service.Error!);
        }

        var manifest = await manifestBuilder.BuildAsync(
            context.Deployment.DesiredState,
            context.ResourcePrefix,
            cancellationToken);
        if (!manifest.IsSuccess)
        {
            return StepOutcome.Failed(manifest.Error!);
        }

        var updated = await ConfigureEventStackEnvironmentAsync(
            context,
            service.Value!.ExternalReference,
            manifest.Value!,
            cancellationToken);
        return updated.IsSuccess
            ? StepOutcome.Succeeded(
                ProvisioningOperationSteps.StartEventStack,
                null,
                service.Value.ExternalReference)
            : StepOutcome.Failed(updated.Error!);
    }

    private async Task<CommandResult<bool>> ConfigureEventStackEnvironmentAsync(
        ProvisioningContext context,
        string serviceReference,
        EventStackManifest manifest,
        CancellationToken cancellationToken)
    {
        var instance = await managedInstances.GetByDeploymentIdAsync(
            context.Deployment.Id,
            cancellationToken);
        if (instance is null || instance.RegistrationState != InstanceRegistrationState.Pending)
        {
            return await coolifyClient.UpdateServiceEnvironmentAsync(
                context.Connection.Endpoint,
                serviceReference,
                manifest.EnvironmentVariables,
                Credential(context),
                cancellationToken);
        }

        var challengeRepository = registrationChallenges;
        var secretStore = registrationBootstrapSecrets;
        var endpoint = registrationEndpoint;
        if (instance.EventDeploymentMode != EventDeploymentMode.SingleTenant
            || challengeRepository is null
            || secretStore is null
            || endpoint is null)
        {
            return CommandResult<bool>.Failed(new ApplicationError(
                "dedicated_registration_contract_invalid",
                ApplicationErrorCategory.Conflict,
                "The managed registration configuration is incomplete."));
        }

        var challenge = await challengeRepository.GetActiveByInstanceIdAsync(
            instance.Id,
            cancellationToken);
        if (challenge is null || challenge.DeploymentId != context.Deployment.Id)
        {
            return CommandResult<bool>.Failed(new ApplicationError(
                "dedicated_registration_challenge_unavailable",
                ApplicationErrorCategory.Conflict,
                "The managed registration challenge is unavailable."));
        }

        try
        {
            return await secretStore.UseAsync(
                challenge.Id,
                async (token, callbackCancellationToken) =>
                {
                    var variables = manifest.EnvironmentVariables.Concat([
                        new CoolifyServiceEnvironmentVariable(
                            EventManagementContract.ManagedModeEnvironmentVariable,
                            "true",
                            false),
                        new CoolifyServiceEnvironmentVariable(
                            EventManagementContract.ControlPlaneUrlEnvironmentVariable,
                            endpoint.BaseUri.AbsoluteUri.TrimEnd('/'),
                            false),
                        new CoolifyServiceEnvironmentVariable(
                            EventManagementContract.ManagedInstanceIdEnvironmentVariable,
                            instance.Id.ToString("D"),
                            false),
                        new CoolifyServiceEnvironmentVariable(
                            EventManagementContract.RegistrationTokenEnvironmentVariable,
                            token.ToString(),
                            true)
                    ]).ToArray();
                    return await coolifyClient.UpdateServiceEnvironmentAsync(
                        context.Connection.Endpoint,
                        serviceReference,
                        variables,
                        Credential(context),
                        callbackCancellationToken);
                },
                cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or KeyNotFoundException)
        {
            return CommandResult<bool>.Failed(new ApplicationError(
                "dedicated_registration_secret_unavailable",
                ApplicationErrorCategory.Dependency,
                "The ephemeral registration secret is unavailable."));
        }
    }

    private async Task<StepOutcome> StartEventStackAsync(
        ProvisioningOperation operation,
        ProvisioningContext context,
        CancellationToken cancellationToken)
    {
        if (HasPriorAmbiguousMutationAttempt(operation))
        {
            return ProviderConflict(
                "service_start_effect_ambiguous",
                "The prior Coolify start effect is unknown and requires reconciliation.");
        }

        var service = await RequiredOwnedServiceAsync(operation, context, cancellationToken);
        if (!service.IsSuccess)
        {
            return StepOutcome.Failed(service.Error!);
        }

        var started = await coolifyClient.StartServiceAsync(
            context.Connection.Endpoint,
            service.Value!.ExternalReference,
            Credential(context),
            cancellationToken);
        return started.IsSuccess
            ? StepOutcome.Succeeded(
                ProvisioningOperationSteps.ReconcileObservedState,
                null,
                service.Value.ExternalReference)
            : StepOutcome.Failed(started.Error!);
    }

    private async Task<StepOutcome> ReconcileObservedStateAsync(
        ProvisioningOperation operation,
        ProvisioningContext context,
        CancellationToken cancellationToken)
    {
        var service = await RequiredOwnedServiceAsync(operation, context, cancellationToken);
        if (!service.IsSuccess)
        {
            return StepOutcome.Failed(service.Error!);
        }

        var serviceResource = service.Value!;

        var placement = await LoadPlacementAsync(operation, context, cancellationToken);
        if (!placement.IsSuccess)
        {
            return StepOutcome.Failed(placement.Error!);
        }

        var manifest = await manifestBuilder.BuildAsync(
            context.Deployment.DesiredState,
            context.ResourcePrefix,
            cancellationToken);
        if (!manifest.IsSuccess)
        {
            return StepOutcome.Failed(manifest.Error!);
        }

        var definition = new CoolifyServiceDefinition(
            placement.Value!.Project.ExternalReference,
            placement.Value.Environment.ExternalReference,
            context.Deployment.DesiredState.TargetServerUuid,
            $"{context.ResourcePrefix}-stack",
            $"ISLAMU Event deployment {RequiredDeploymentId(operation):D}",
            manifest.Value!.DockerCompose,
            manifest.Value.Domains);
        var observed = await coolifyClient.ObserveServiceStateAsync(
            context.Connection.Endpoint,
            serviceResource.ExternalReference,
            definition,
            manifest.Value.EnvironmentVariables,
            Credential(context),
            cancellationToken);
        if (!observed.IsSuccess)
        {
            return StepOutcome.Failed(observed.Error!);
        }

        return observed.Value!.MatchesDesiredState
            ? StepOutcome.Succeeded(
                ProvisioningOperationSteps.Completed,
                null,
                serviceResource.ExternalReference)
            : ProviderConflict(
                "observed_state_drift",
                "The observed Coolify service state does not match the approved deployment revision.");
    }

    private async Task<CommandResult<Placement>> LoadPlacementAsync(
        ProvisioningOperation operation,
        ProvisioningContext context,
        CancellationToken cancellationToken)
    {
        var project = await RequiredResourceAsync(
            RequiredDeploymentId(operation),
            DeploymentProviderResourceKind.Project,
            context.ResourcePrefix,
            cancellationToken);
        if (!project.IsSuccess)
        {
            return CommandResult<Placement>.Failed(project.Error!);
        }

        var environmentKey = $"{project.Value!.ExternalReference}/production";
        var environment = await RequiredResourceAsync(
            RequiredDeploymentId(operation),
            DeploymentProviderResourceKind.Environment,
            environmentKey,
            cancellationToken);
        if (!environment.IsSuccess)
        {
            return CommandResult<Placement>.Failed(environment.Error!);
        }

        var environments = await coolifyClient.ListEnvironmentsAsync(
            context.Connection.Endpoint,
            project.Value.ExternalReference,
            Credential(context),
            cancellationToken);
        if (!environments.IsSuccess)
        {
            return CommandResult<Placement>.Failed(environments.Error!);
        }

        var servers = await coolifyClient.ListServersAsync(
            context.Connection.Endpoint,
            Credential(context),
            cancellationToken);
        if (!servers.IsSuccess)
        {
            return CommandResult<Placement>.Failed(servers.Error!);
        }

        var environmentMatches = environments.Value!
            .Where(value => string.Equals(
                value.Uuid,
                environment.Value!.ExternalReference,
                StringComparison.Ordinal))
            .ToArray();
        var serverMatches = servers.Value!
            .Where(value => string.Equals(
                value.Uuid,
                context.Deployment.DesiredState.TargetServerUuid,
                StringComparison.Ordinal))
            .ToArray();
        return environmentMatches.Length == 1 && serverMatches.Length == 1
            ? CommandResult<Placement>.Succeeded(new(
                project.Value,
                environment.Value!,
                environmentMatches[0].Id,
                serverMatches[0].Id))
            : CommandResult<Placement>.Failed(new ApplicationError(
                "coolify_placement_unavailable",
                ApplicationErrorCategory.Conflict,
                "The approved Coolify environment or server placement is unavailable."));
    }

    private async Task<CommandResult<DeploymentProviderResource>> RequiredOwnedServiceAsync(
        ProvisioningOperation operation,
        ProvisioningContext context,
        CancellationToken cancellationToken)
    {
        var result = await RequiredResourceAsync(
            RequiredDeploymentId(operation),
            DeploymentProviderResourceKind.Service,
            $"{context.ResourcePrefix}-stack",
            cancellationToken);
        return result.IsSuccess && !result.Value!.CanMutate
            ? CommandResult<DeploymentProviderResource>.Failed(new ApplicationError(
                "service_not_owned",
                ApplicationErrorCategory.Conflict,
                "The Coolify service is not owned by this Control Plane deployment."))
            : result;
    }

    private async Task<CommandResult<DeploymentProviderResource>> RequiredResourceAsync(
        Guid deploymentId,
        DeploymentProviderResourceKind kind,
        string logicalKey,
        CancellationToken cancellationToken)
    {
        var resource = await resources.GetAsync(deploymentId, kind, logicalKey, cancellationToken);
        return resource is null
            ? CommandResult<DeploymentProviderResource>.Failed(new ApplicationError(
                "provider_resource_reference_missing",
                ApplicationErrorCategory.Conflict,
                "A required provider resource reference is missing."))
            : CommandResult<DeploymentProviderResource>.Succeeded(resource);
    }

    private static ConnectorCredentialReference Credential(ProvisioningContext context) =>
        new(context.Connection.RequireCredentialReference());

    private static bool HasPriorAmbiguousCreateAttempt(ProvisioningOperation operation) =>
        operation.Attempts.Any(attempt =>
            string.Equals(attempt.Step, operation.CurrentStep, StringComparison.Ordinal)
            && (attempt.Status == OperationAttemptStatus.Abandoned
                || attempt.Status == OperationAttemptStatus.Failed
                && attempt.ErrorCode is "coolify_timeout"
                    or "coolify_unreachable"
                    or "coolify_unavailable"
                    or "coolify_invalid_response"));

    private static bool HasPriorAmbiguousMutationAttempt(ProvisioningOperation operation) =>
        HasPriorAmbiguousCreateAttempt(operation);

    private static ResourceObservation Observation(
        ProvisioningContext context,
        DeploymentProviderResource resource) =>
        Observation(
            context,
            resource.Kind,
            resource.LogicalKey,
            resource.ExternalReference,
            resource.Ownership);

    private static ResourceObservation Observation(
        ProvisioningContext context,
        DeploymentProviderResourceKind kind,
        string logicalKey,
        string externalReference,
        ProviderResourceOwnership ownership) =>
        new(
            kind,
            logicalKey,
            externalReference,
            context.Connection.Id,
            ownership);

    private static StepOutcome ProviderConflict(string code, string message) =>
        StepOutcome.Failed(new ApplicationError(code, ApplicationErrorCategory.Conflict, message));

    private static ApplicationError InvalidProviderResponse() =>
        new(
            "coolify_invalid_response",
            ApplicationErrorCategory.Dependency,
            "Coolify returned an invalid mutation response.");

    private sealed record Placement(
        DeploymentProviderResource Project,
        DeploymentProviderResource Environment,
        int EnvironmentId,
        int ServerId);
}
