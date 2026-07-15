// ABOUTME: Defines secret-free managed-instance provider reconciliation views and history.
// ABOUTME: Preserves desired and observed snapshot projection semantics without provider mutation.

using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Observability;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Observability;
using Event.ControlPlane.Domain.Operations;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.ManagedInstances;

public sealed record ProviderReconciliationView(
    Guid Id,
    Guid ManagedEventInstanceId,
    Guid DeploymentId,
    Guid InfrastructureConnectionId,
    long DesiredRevision,
    string DesiredSpecificationHash,
    string DesiredPreviewHash,
    string DesiredStateHash,
    string ObservedStateHash,
    IReadOnlyList<string> DriftCodes,
    ProviderResourceOwnership ServiceOwnership,
    bool IsDrifted,
    bool IsIndeterminate,
    bool IsFresh,
    DateTimeOffset ObservedAt,
    DateTimeOffset FreshUntil,
    bool CanReconcileProvider,
    Uri? ProviderOrigin,
    IReadOnlyList<ManagedInstanceOperationalCapabilityView> Capabilities)
{
    internal static ProviderReconciliationView From(
        ProviderReconciliationSnapshot snapshot,
        DateTimeOffset viewedAt,
        bool canReconcileProvider,
        Uri? providerOrigin,
        IReadOnlyList<ManagedInstanceOperationalCapabilityView> capabilities) =>
        new(
            snapshot.Id,
            snapshot.ManagedEventInstanceId,
            snapshot.DeploymentId,
            snapshot.InfrastructureConnectionId,
            snapshot.DesiredRevision,
            snapshot.DesiredSpecificationHash,
            snapshot.DesiredPreviewHash,
            snapshot.DesiredStateHash,
            snapshot.ObservedStateHash,
            snapshot.DriftCodes.Select(ProviderReconciliationDriftCodes.ToCode).ToArray(),
            snapshot.ServiceOwnership,
            snapshot.IsDrifted,
            snapshot.IsIndeterminate,
            snapshot.IsFreshAt(viewedAt),
            snapshot.ObservedAt,
            snapshot.FreshUntil,
            canReconcileProvider,
            providerOrigin,
            capabilities);
}

public sealed record ProviderReconciliationHistoryView(
    Guid ManagedEventInstanceId,
    bool CanReconcileProvider,
    IReadOnlyList<ProviderReconciliationView> Items);
