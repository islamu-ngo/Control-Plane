// ABOUTME: Defines approved-revision provisioning and operation-cancellation mutation requests.
// ABOUTME: Preserves MediatR result types and resource-authorization request metadata.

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
public sealed record ProvisionApprovedRevisionCommand(
    Guid DeploymentId,
    long Revision,
    string SpecificationHash,
    string PreviewHash,
    string IdempotencyKey)
    : IRequest<CommandResult<ProvisioningOperationView>>, IAuthorizedRequest;


public sealed record RequestProvisioningOperationCancellationCommand(Guid OperationId)
    : IRequest<CommandResult<ProvisioningOperationView>>, IAuthorizedRequest;

