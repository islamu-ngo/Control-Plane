// ABOUTME: Defines the partner-owned provisioning operation detail query.
// ABOUTME: Preserves its MediatR response and resource-authorization classification.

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
public sealed record GetProvisioningOperationQuery(Guid OperationId)
    : IRequest<CommandResult<ProvisioningOperationView>>, IAuthorizedRequest;
