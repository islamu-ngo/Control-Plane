// ABOUTME: Resolves the fixed Event resource graph against bounded, secret-free Coolify observations.
// ABOUTME: Produces deterministic create, update, no-op, and blocked steps without mutating provider state.

using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Domain.Deployments;

namespace Event.ControlPlane.Application.Features.Deployments;

public sealed record CoolifyDeploymentObservation(
    IReadOnlyList<CoolifyServerSummary> Servers,
    IReadOnlyList<CoolifyProjectSummary> Projects,
    IReadOnlyList<CoolifyEnvironmentSummary> Environments,
    IReadOnlyList<CoolifyServiceSummary> Services);

public sealed class EventDeploymentPreviewBuilder
{
    private const string PostgreSqlVersion = "18-alpine";
    private const string RedisVersion = "7-alpine";
    private const string ManagedKeycloakVersion = "26.1.2";

    public DeploymentPreviewDocument Build(
        Guid deploymentId,
        EventDeploymentSpecification specification,
        string specificationHash,
        CoolifyDeploymentObservation observation)
    {
        ArgumentNullException.ThrowIfNull(specification);
        ArgumentNullException.ThrowIfNull(observation);
        var steps = new List<DeploymentPreviewStep>();
        var compatibility = new List<DeploymentCompatibility>();
        var warnings = new HashSet<string>(StringComparer.Ordinal)
        {
            "coolify_database_state_unobservable",
            "coolify_resource_state_unobservable",
            "event_api_owned_migrations_must_be_disabled"
        };
        var prefix = EventDeploymentResourceNaming.Prefix(deploymentId);
        var targetServer = ResolveServer(specification, observation, steps, compatibility);
        var environmentId = ResolveProjectAndEnvironment(
            prefix,
            specification,
            observation,
            steps,
            compatibility);
        var stackExists = ResolveServiceStack(
            prefix,
            specification.EventVersion,
            targetServer,
            environmentId,
            observation.Services,
            steps);
        AddOwnedStep(steps, stackExists, "service", $"{prefix}-migration", specification.EventVersion, []);
        AddOwnedStep(steps, stackExists, "service", $"{prefix}-api", specification.EventVersion, []);
        AddOwnedStep(steps, stackExists, "service", $"{prefix}-ui", specification.EventVersion, []);
        AddOwnedStep(
            steps,
            stackExists,
            "database",
            $"{prefix}-postgres",
            PostgreSqlVersion,
            ["databaseCredentials"]);
        AddOwnedStep(
            steps,
            stackExists,
            "service",
            $"{prefix}-redis",
            RedisVersion,
            RedisPurposes(specification));
        AddOwnedStep(steps, stackExists, "volume", $"{prefix}-postgres-data", null, []);
        AddOwnedStep(steps, stackExists, "volume", $"{prefix}-redis-data", null, []);
        AddOwnedStep(steps, stackExists, "volume", $"{prefix}-data-protection", null, []);
        if (specification.Storage.Mode == EventStorageMode.LocalPersistent)
        {
            AddOwnedStep(steps, stackExists, "volume", $"{prefix}-event-storage", null, []);
        }
        else
        {
            compatibility.Add(new(
                "object-storage",
                DeploymentCompatibilityState.Compatible,
                "external_s3_configuration_supported"));
        }

        if (specification.Identity.Mode == EventKeycloakMode.Managed)
        {
            warnings.Add("managed_keycloak_version_requires_compatibility_approval");
            AddOwnedStep(
                steps,
                stackExists,
                "database",
                $"{prefix}-keycloak-postgres",
                PostgreSqlVersion,
                ["keycloakDatabase"]);
            AddOwnedStep(
                steps,
                stackExists,
                "service",
                $"{prefix}-keycloak",
                ManagedKeycloakVersion,
                ["keycloakAdmin", "keycloakDatabase"]);
            AddOwnedStep(
                steps,
                stackExists,
                "job",
                $"{prefix}-keycloak-init",
                ManagedKeycloakVersion,
                ["keycloakAdmin", "keycloakClientSecret"]);
        }
        else
        {
            compatibility.Add(new(
                "keycloak",
                DeploymentCompatibilityState.Compatible,
                "external_keycloak_configuration_supported"));
        }

        if (specification.Email.Mode == EventEmailMode.ExternalSmtp)
        {
            compatibility.Add(new(
                "email",
                DeploymentCompatibilityState.Compatible,
                "external_smtp_configuration_supported"));
        }
        else
        {
            warnings.Add("event_email_disabled");
        }

        AddErasureDurabilityCompatibility(specification, compatibility, warnings);

        steps.Add(new(
            "domain",
            specification.Domains.PublicBaseUri.Host,
            stackExists ? DeploymentPreviewAction.Update : DeploymentPreviewAction.Create,
            stackExists ? DeploymentPreviewRisk.Medium : DeploymentPreviewRisk.Low,
            "bff_public_origin_reconcile",
            null,
            [],
            stackExists ? "restore_previous_owned_domain" : "remove_owned_domain"));
        steps.Add(new(
            "configuration",
            $"{prefix}-event-settings",
            stackExists ? DeploymentPreviewAction.Update : DeploymentPreviewAction.Create,
            stackExists ? DeploymentPreviewRisk.Medium : DeploymentPreviewRisk.Low,
            "typed_event_configuration_reconcile",
            specification.EventVersion,
            SecretPurposes(specification),
            stackExists ? "restore_previous_owned_configuration" : "remove_owned_configuration"));

        compatibility.Add(new(
            "event-release",
            DeploymentCompatibilityState.Compatible,
            $"event_{specification.ReleaseChannel.ToString().ToLowerInvariant()}_release"));
        compatibility.Add(new(
            "event-deployment-mode",
            DeploymentCompatibilityState.Compatible,
            $"event_{specification.EventDeploymentMode.ToString().ToLowerInvariant()}_mode"));
        compatibility.Add(new(
            "migration-ownership",
            DeploymentCompatibilityState.Warning,
            "dedicated_migration_job_required"));
        compatibility.Add(new(
            "coolify-database-discovery",
            DeploymentCompatibilityState.Warning,
            "typed_database_contract_unavailable"));
        compatibility.Add(new(
            "coolify-resource-discovery",
            DeploymentCompatibilityState.Warning,
            "typed_resource_contract_unavailable"));
        AddInfrastructurePlacementCompatibility(specification, compatibility, warnings);

        var orderedSteps = steps
            .OrderBy(step => step.ResourceKind, StringComparer.Ordinal)
            .ThenBy(step => step.ResourceKey, StringComparer.Ordinal)
            .ThenBy(step => step.Action)
            .ToArray();
        return new DeploymentPreviewDocument(
            specificationHash,
            specification.EventDeploymentMode,
            specification.InfrastructurePlacement,
            OverallRisk(orderedSteps),
            ResolveAllocation(specification),
            compatibility
                .OrderBy(item => item.Component, StringComparer.Ordinal)
                .ThenBy(item => item.Code, StringComparer.Ordinal)
                .ToArray(),
            warnings.Order(StringComparer.Ordinal).ToArray(),
            orderedSteps,
            [
                "compensate_only_resources_owned_by_this_deployment",
                "never_delete_unknown_provider_resources",
                "restore_last_approved_revision_for_owned_updates"
            ]);
    }

    private static EventResourceAllocation ResolveAllocation(
        EventDeploymentSpecification specification)
    {
        var retentionDays = specification.BackupProfile == EventBackupProfile.Extended30Days
            ? 30
            : 7;
        return specification.ResourceProfile switch
        {
            EventResourceProfile.Small => new(
                specification.ResourceProfile,
                500,
                512,
                250,
                256,
                500,
                1_024,
                20,
                128,
                retentionDays),
            EventResourceProfile.Standard => new(
                specification.ResourceProfile,
                1_000,
                1_024,
                500,
                512,
                1_000,
                2_048,
                50,
                256,
                retentionDays),
            EventResourceProfile.Large => new(
                specification.ResourceProfile,
                2_000,
                2_048,
                1_000,
                1_024,
                2_000,
                4_096,
                100,
                512,
                retentionDays),
            _ => throw new InvalidOperationException("The Event resource profile is unsupported.")
        };
    }

    private static void AddInfrastructurePlacementCompatibility(
        EventDeploymentSpecification specification,
        ICollection<DeploymentCompatibility> compatibility,
        ISet<string> warnings)
    {
        switch (specification.InfrastructurePlacement)
        {
            case InfrastructurePlacement.ExistingManagedResources:
                compatibility.Add(new(
                    "infrastructure-placement",
                    DeploymentCompatibilityState.Compatible,
                    "existing_managed_resources"));
                break;
            case InfrastructurePlacement.DedicatedServer:
                compatibility.Add(new(
                    "infrastructure-placement",
                    DeploymentCompatibilityState.Warning,
                    "dedicated_server_exclusivity_not_observable"));
                warnings.Add("dedicated_server_exclusivity_requires_operator_confirmation");
                break;
            case InfrastructurePlacement.IsolatedProjectOnSharedServer:
                compatibility.Add(new(
                    "infrastructure-placement",
                    DeploymentCompatibilityState.Compatible,
                    "isolated_project_on_shared_server"));
                break;
        }
    }

    private static void AddErasureDurabilityCompatibility(
        EventDeploymentSpecification specification,
        ICollection<DeploymentCompatibility> compatibility,
        ISet<string> warnings)
    {
        switch (specification.LocationPrivacyErasureDurabilityMode)
        {
            case LocationPrivacyErasureDurabilityMode.ApplicationDatabase:
                compatibility.Add(new(
                    "location-privacy-erasure-durability",
                    DeploymentCompatibilityState.Warning,
                    "application_database_has_no_independent_restore_replay"));
                warnings.Add("pre_erasure_application_backup_can_restore_erased_location_pii");
                break;
            case LocationPrivacyErasureDurabilityMode.RetainedAuthority:
                compatibility.Add(new(
                    "location-privacy-erasure-durability",
                    DeploymentCompatibilityState.Warning,
                    "retained_authority_requires_independent_restore_set_and_pretraffic_replay"));
                warnings.Add("retain_authority_evidence_after_durability_downgrade");
                break;
            default:
                throw new InvalidOperationException(
                    "The location-privacy erasure durability mode is unsupported.");
        }
    }

    private static CoolifyServerSummary? ResolveServer(
        EventDeploymentSpecification specification,
        CoolifyDeploymentObservation observation,
        ICollection<DeploymentPreviewStep> steps,
        ICollection<DeploymentCompatibility> compatibility)
    {
        var matches = observation.Servers
            .Where(server => string.Equals(
                server.Uuid,
                specification.TargetServerUuid,
                StringComparison.Ordinal))
            .ToArray();
        if (matches.Length != 1 || matches[0].IsReachable == false || matches[0].IsUsable == false)
        {
            steps.Add(Blocked("server", specification.TargetServerUuid, "target_server_unavailable"));
            compatibility.Add(new(
                "target-server",
                DeploymentCompatibilityState.Blocked,
                "target_server_unavailable"));
            return null;
        }

        var state = matches[0].IsReachable == true && matches[0].IsUsable == true
            ? DeploymentCompatibilityState.Compatible
            : DeploymentCompatibilityState.Warning;
        compatibility.Add(new("target-server", state, state == DeploymentCompatibilityState.Compatible
            ? "target_server_ready"
            : "target_server_state_incomplete"));
        steps.Add(new(
            "server",
            specification.TargetServerUuid,
            DeploymentPreviewAction.NoOp,
            DeploymentPreviewRisk.None,
            "target_server_selected",
            null,
            [],
            "no_change"));
        return matches[0];
    }

    private static int? ResolveProjectAndEnvironment(
        string prefix,
        EventDeploymentSpecification specification,
        CoolifyDeploymentObservation observation,
        ICollection<DeploymentPreviewStep> steps,
        ICollection<DeploymentCompatibility> compatibility)
    {
        if (specification.InfrastructurePlacement != InfrastructurePlacement.ExistingManagedResources)
        {
            var collisions = observation.Projects.Count(project => string.Equals(
                project.Name,
                prefix,
                StringComparison.Ordinal));
            if (collisions > 0)
            {
                steps.Add(Blocked("project", prefix, "derived_project_name_collision"));
                compatibility.Add(new(
                    "project",
                    DeploymentCompatibilityState.Blocked,
                    "derived_project_name_collision"));
                return null;
            }

            AddCreateStep(steps, "project", prefix, null, []);
            AddCreateStep(steps, "environment", $"{prefix}/production", null, []);
            compatibility.Add(new(
                "project",
                DeploymentCompatibilityState.Compatible,
                "new_isolated_project"));
            return null;
        }

        var projectMatches = observation.Projects
            .Where(project => string.Equals(
                project.Uuid,
                specification.ExistingProjectUuid,
                StringComparison.Ordinal))
            .ToArray();
        if (projectMatches.Length != 1)
        {
            steps.Add(Blocked(
                "project",
                specification.ExistingProjectUuid!,
                "existing_project_not_found"));
            compatibility.Add(new(
                "project",
                DeploymentCompatibilityState.Blocked,
                "existing_project_not_found"));
            return null;
        }

        steps.Add(new(
            "project",
            specification.ExistingProjectUuid!,
            DeploymentPreviewAction.NoOp,
            DeploymentPreviewRisk.None,
            "existing_project_selected",
            null,
            [],
            "no_change"));
        var environments = observation.Environments
            .Where(environment => string.Equals(
                    environment.ProjectUuid,
                    specification.ExistingProjectUuid,
                    StringComparison.Ordinal)
                && string.Equals(environment.Name, "production", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (environments.Length > 1)
        {
            steps.Add(Blocked(
                "environment",
                $"{specification.ExistingProjectUuid}/production",
                "production_environment_ambiguous"));
            return null;
        }

        if (environments.Length == 0)
        {
            AddCreateStep(
                steps,
                "environment",
                $"{specification.ExistingProjectUuid}/production",
                null,
                []);
            return null;
        }

        steps.Add(new(
            "environment",
            $"{specification.ExistingProjectUuid}/production",
            DeploymentPreviewAction.NoOp,
            DeploymentPreviewRisk.None,
            "production_environment_exists",
            null,
            [],
            "no_change"));
        return environments[0].Id;
    }

    private static bool ResolveServiceStack(
        string prefix,
        string eventVersion,
        CoolifyServerSummary? targetServer,
        int? environmentId,
        IReadOnlyList<CoolifyServiceSummary> services,
        ICollection<DeploymentPreviewStep> steps)
    {
        var key = $"{prefix}-stack";
        var matches = services.Where(service => string.Equals(service.Name, key, StringComparison.Ordinal)).ToArray();
        if (matches.Length > 1
            || matches.Length == 1 && targetServer is not null && matches[0].ServerId != targetServer.Id
            || matches.Length == 1 && environmentId is not null && matches[0].EnvironmentId != environmentId)
        {
            steps.Add(Blocked("coolify-service", key, "service_identity_collision"));
            return false;
        }

        if (matches.Length == 0)
        {
            if (targetServer is null
                || steps.Any(step =>
                    step.Action == DeploymentPreviewAction.Blocked
                    && step.ResourceKind is "project" or "environment"))
            {
                steps.Add(Blocked("coolify-service", key, "service_prerequisite_blocked"));
                return false;
            }

            steps.Add(Create("coolify-service", key, eventVersion, []));
            return false;
        }

        steps.Add(new DeploymentPreviewStep(
            "coolify-service",
            key,
            DeploymentPreviewAction.Update,
            DeploymentPreviewRisk.Medium,
            "existing_owned_stack_requires_reconcile",
            eventVersion,
            [],
            "restore_previous_owned_stack"));
        return true;
    }

    private static IReadOnlyList<string> SecretPurposes(EventDeploymentSpecification specification)
    {
        var purposes = new List<string>
        {
            "databaseCredentials",
            "setupToken",
            "keycloakClientSecret"
        };
        if (specification.Secrets.KeycloakAdmin is not null)
        {
            purposes.Add("keycloakAdmin");
            purposes.Add("keycloakDatabase");
        }

        if (specification.Secrets.ObjectStorage is not null)
        {
            purposes.Add("objectStorage");
        }

        if (specification.Secrets.Smtp is not null)
        {
            purposes.Add("smtp");
        }

        if (specification.Secrets.Redis is not null)
        {
            purposes.Add("redis");
        }

        if (specification.Secrets.LocationPrivacyAuthority is not null)
        {
            purposes.Add("locationPrivacyAuthority");
        }

        return purposes.Order(StringComparer.Ordinal).ToArray();
    }

    private static IReadOnlyList<string> RedisPurposes(EventDeploymentSpecification specification) =>
        specification.Secrets.Redis is null ? [] : ["redis"];

    private static DeploymentPreviewRisk OverallRisk(IEnumerable<DeploymentPreviewStep> steps)
    {
        var actions = steps.Select(step => step.Action).ToArray();
        if (actions.Contains(DeploymentPreviewAction.Blocked))
        {
            return DeploymentPreviewRisk.High;
        }

        if (actions.Contains(DeploymentPreviewAction.Update))
        {
            return DeploymentPreviewRisk.Medium;
        }

        return actions.Contains(DeploymentPreviewAction.Create)
            ? DeploymentPreviewRisk.Low
            : DeploymentPreviewRisk.None;
    }

    private static void AddCreateStep(
        ICollection<DeploymentPreviewStep> steps,
        string kind,
        string key,
        string? version,
        IReadOnlyList<string> secretPurposes) =>
        steps.Add(Create(kind, key, version, secretPurposes));

    private static void AddOwnedStep(
        ICollection<DeploymentPreviewStep> steps,
        bool stackExists,
        string kind,
        string key,
        string? version,
        IReadOnlyList<string> secretPurposes) =>
        steps.Add(stackExists
            ? new DeploymentPreviewStep(
                kind,
                key,
                DeploymentPreviewAction.Update,
                DeploymentPreviewRisk.Medium,
                "owned_stack_component_requires_reconcile",
                version,
                secretPurposes,
                "restore_previous_owned_stack")
            : Create(kind, key, version, secretPurposes));

    private static DeploymentPreviewStep Create(
        string kind,
        string key,
        string? version,
        IReadOnlyList<string> secretPurposes) =>
        new(
            kind,
            key,
            DeploymentPreviewAction.Create,
            DeploymentPreviewRisk.Low,
            "owned_resource_missing",
            version,
            secretPurposes,
            "remove_owned_resource");

    private static DeploymentPreviewStep Blocked(string kind, string key, string reason) =>
        new(
            kind,
            key,
            DeploymentPreviewAction.Blocked,
            DeploymentPreviewRisk.High,
            reason,
            null,
            [],
            "resolve_precondition");
}
