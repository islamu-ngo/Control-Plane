// ABOUTME: Defines partner-owned provisioning operation and attempt view contracts.
// ABOUTME: Preserves operation lifecycle, reconciliation, error, and audit projection shapes.

using System.Globalization;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Features.ManagedInstances;
using Event.ControlPlane.Application.Features.Partners;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Operations;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.Operations;

public sealed record OperationAttemptView(
    Guid Id,
    int Number,
    string Step,
    OperationAttemptStatus Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    string? ErrorCode,
    string? ExternalCorrelationReference);

public sealed record ProvisioningOperationView(
    Guid Id,
    Guid? DeploymentId,
    Guid? ManagedEventInstanceId,
    Guid? ClientOnboardingOrderId,
    ProvisioningOperationKind Kind,
    ProvisioningOperationStatus Status,
    long DesiredStateVersion,
    long? ApprovedRevision,
    string? SpecificationHash,
    string? DesiredStateHash,
    string? ObservedStateHash,
    string CurrentStep,
    OperationReconciliationStatus ReconciliationStatus,
    DateTimeOffset? NextAttemptAt,
    DateTimeOffset? CancellationRequestedAt,
    string? TerminalErrorCode,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<OperationAttemptView> Attempts)
{
    internal static ProvisioningOperationView From(ProvisioningOperation operation) =>
        new(
            operation.Id,
            operation.DeploymentId,
            operation.ManagedEventInstanceId,
            operation.ClientOnboardingOrderId,
            operation.Kind,
            operation.Status,
            operation.DesiredStateVersion,
            operation.ApprovedRevision,
            operation.SpecificationHash,
            operation.DesiredStateHash,
            operation.ObservedStateHash,
            operation.CurrentStep,
            operation.ReconciliationStatus,
            operation.NextAttemptAt,
            operation.CancellationRequestedAt,
            operation.TerminalErrorCode,
            operation.CreatedAt,
            operation.UpdatedAt,
            operation.CompletedAt,
            operation.Attempts.Select(attempt => new OperationAttemptView(
                attempt.Id,
                attempt.Number,
                attempt.Step,
                attempt.Status,
                attempt.StartedAt,
                attempt.CompletedAt,
                attempt.ErrorCode,
                attempt.ExternalCorrelationReference)).ToArray());
}
