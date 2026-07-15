// ABOUTME: Defines approved-revision provisioning and operation-cancellation mutation requests.
// ABOUTME: Preserves MediatR result types and resource-authorization request metadata.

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
public sealed record ProvisionApprovedRevisionCommand(
    Guid DeploymentId,
    long Revision,
    string SpecificationHash,
    string PreviewHash,
    string IdempotencyKey)
    : IRequest<CommandResult<ProvisioningOperationView>>, IAuthorizedRequest;


public sealed record RequestProvisioningOperationCancellationCommand(Guid OperationId)
    : IRequest<CommandResult<ProvisioningOperationView>>, IAuthorizedRequest;

