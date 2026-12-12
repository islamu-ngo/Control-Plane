// ABOUTME: Defines partner-owned provisioning operation and attempt view contracts.
// ABOUTME: Preserves operation lifecycle, reconciliation, error, and audit projection shapes.

using System.Globalization;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ControlPlane.Application.Abstractions;
using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using ControlPlane.Application.Features.Deployments;
using ControlPlane.Application.Features.ManagedInstances;
using ControlPlane.Application.Features.Partners;
using ControlPlane.Application.Persistence;
using ControlPlane.Domain.Deployments;
using ControlPlane.Domain.Evidence;
using ControlPlane.Domain.Operations;
using FluentValidation;
using MediatR;

namespace ControlPlane.Application.Features.Operations;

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
