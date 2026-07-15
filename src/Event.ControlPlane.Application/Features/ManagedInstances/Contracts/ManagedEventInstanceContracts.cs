// ABOUTME: Defines managed Event instance views, provider bindings, health, incidents, and capabilities.
// ABOUTME: Preserves the existing secret-free projection shapes and mapping behavior.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Features.Partners;
using Event.ControlPlane.Application.Features.Operations;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Application.Specifications;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Observability;
using Event.ControlPlane.Domain.Operations;
using Event.ControlPlane.Domain.Registration;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.ManagedInstances;

public sealed record ManagedEventInstanceView(
    Guid Id,
    Guid CustomerAccountId,
    Guid? DeploymentId,
    string DisplayName,
    EventDeploymentMode EventDeploymentMode,
    ManagedEventEnvironment Environment,
    ManagedEventInstanceOrigin Origin,
    Uri PublicEndpoint,
    Uri? ManagementEndpoint,
    Guid? EventInstanceId,
    string? EventVersion,
    string? ManagementApiVersion,
    InstanceRegistrationState RegistrationState,
    InstanceTrustState TrustState,
    InstanceCompatibilityState CompatibilityState,
    bool CanBindProviderResources,
    bool CanIssueRegistrationChallenge,
    bool CanRefreshStatus,
    bool CanRestart,
    bool CanRedeploy,
    bool CanReconcileProvider,
    IReadOnlyList<ManagedInstanceProviderResourceBindingView> ProviderBindings,
    ManagedEventInstanceHealthView? LatestHealth,
    ProviderReconciliationView? LatestProviderReconciliation,
    IReadOnlyList<ManagedInstanceOperationalCapabilityView> OperationalCapabilities,
    IReadOnlyList<ManagedInstanceOperationalWarningView> OperationalWarnings,
    IReadOnlyList<ManagedInstanceIncidentView> Incidents,
    IReadOnlyList<ManagedInstanceOperationalEventView> OperationalEvents,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    internal static ManagedEventInstanceView From(
        ManagedEventInstance instance,
        bool canBindProviderResources,
        bool canIssueRegistrationChallenge = false,
        bool canRefreshStatus = false,
        bool canRestart = false,
        bool canRedeploy = false,
        bool canReconcileProvider = false,
        IReadOnlyList<ManagedInstanceProviderResourceBindingView>? providerBindings = null,
        ManagedEventInstanceHealthView? latestHealth = null,
        ProviderReconciliationView? latestProviderReconciliation = null,
        IReadOnlyList<ManagedInstanceOperationalCapabilityView>? operationalCapabilities = null,
        IReadOnlyList<ManagedInstanceOperationalWarningView>? operationalWarnings = null,
        IReadOnlyList<ManagedInstanceIncidentView>? incidents = null,
        IReadOnlyList<ManagedInstanceOperationalEventView>? operationalEvents = null) =>
        new(
            instance.Id,
            instance.CustomerAccountId,
            instance.DeploymentId,
            instance.DisplayName,
            instance.EventDeploymentMode,
            instance.Environment,
            instance.Origin,
            instance.PublicEndpoint,
            instance.ManagementEndpoint,
            instance.EventInstanceId,
            instance.EventVersion,
            instance.ManagementApiVersion,
            instance.RegistrationState,
            instance.TrustState,
            instance.CompatibilityState,
            canBindProviderResources,
            canIssueRegistrationChallenge,
            canRefreshStatus,
            canRestart,
            canRedeploy,
            canReconcileProvider,
            providerBindings ?? [],
            latestHealth,
            latestProviderReconciliation,
            operationalCapabilities ?? [],
            operationalWarnings ?? [],
            incidents ?? [],
            operationalEvents ?? [],
            instance.CreatedAt,
            instance.UpdatedAt);
}

public enum ManagedInstanceOperationalCapabilityState
{
    Available,
    Unavailable,
    ManualActionRequired
}

public sealed record ManagedInstanceOperationalCapabilityView(
    string Capability,
    ManagedInstanceOperationalCapabilityState State,
    string ReasonCode,
    string Description,
    Uri? DeepLink);

public sealed record ManagedInstanceOperationalWarningView(
    string Code,
    IncidentSeverity Severity,
    string Message,
    DateTimeOffset? ObservedAt);

public sealed record ManagedInstanceIncidentView(
    Guid Id,
    string Code,
    IncidentSeverity Severity,
    IncidentStatus Status,
    string Title,
    DateTimeOffset OpenedAt,
    DateTimeOffset UpdatedAt)
{
    internal static ManagedInstanceIncidentView From(Incident incident) =>
        new(
            incident.Id,
            incident.Code,
            incident.Severity,
            incident.Status,
            incident.Title,
            incident.OpenedAt,
            incident.UpdatedAt);
}

public sealed record ManagedInstanceOperationalEventView(
    string Category,
    string Code,
    string State,
    string? DetailCode,
    Guid? OperationId,
    DateTimeOffset OccurredAt);

public sealed record ManagedEventInstanceHealthView(
    InstanceHealthState HealthState,
    InstanceCompatibilityState CompatibilityState,
    string EventVersion,
    DateTimeOffset ObservedAt,
    DateTimeOffset ReceivedAt)
{
    internal static ManagedEventInstanceHealthView From(InstanceSnapshot snapshot) =>
        new(
            snapshot.HealthState,
            snapshot.CompatibilityState,
            snapshot.EventVersion,
            snapshot.ObservedAt,
            snapshot.ReceivedAt);
}

public sealed record ManagedInstanceProviderResourceBindingView(
    Guid Id,
    Guid ManagedEventInstanceId,
    Guid InfrastructureConnectionId,
    ManagedInstanceProviderResourceKind Kind,
    ManagedInstanceProviderResourceRole Role,
    string ExternalReference,
    ProviderResourceOwnership Ownership,
    DateTimeOffset FirstObservedAt,
    DateTimeOffset LastObservedAt)
{
    internal static ManagedInstanceProviderResourceBindingView From(
        ManagedInstanceProviderResourceBinding binding) =>
        new(
            binding.Id,
            binding.ManagedEventInstanceId,
            binding.InfrastructureConnectionId,
            binding.Kind,
            binding.Role,
            binding.ExternalReference,
            binding.Ownership,
            binding.FirstObservedAt,
            binding.LastObservedAt);
}
