// ABOUTME: Defines managed-instance registration challenge and completion mutation requests.
// ABOUTME: Preserves MediatR responses and the existing resource-authorization classification.

using System.Security.Cryptography;
using System.Text;
using ControlPlane.Application.Abstractions;
using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using ControlPlane.Application.Persistence;
using ControlPlane.Application.Observability;
using ControlPlane.Application.Security;
using ControlPlane.Domain.Deployments;
using ControlPlane.Domain.Evidence;
using ControlPlane.Domain.Registration;
using FluentValidation;
using MediatR;

namespace ControlPlane.Application.Features.ManagedInstances;
public sealed record IssueManagedInstanceRegistrationChallengeCommand(Guid ManagedEventInstanceId)
    : IRequest<CommandResult<ManagedInstanceRegistrationChallengeView>>, IAuthorizedRequest;

public sealed record CompleteManagedInstanceRegistrationCommand(
    Guid ManagedEventInstanceId,
    Guid RegistrationAttemptId,
    Guid EventInstanceId,
    string RegistrationToken,
    string RequestHash,
    string ManagementApiVersion,
    string EventVersion,
    EventDeploymentMode DeploymentMode,
    ManagedInstanceCredentialInput EventToControlPlaneCredential,
    ManagedInstanceCredentialInput ControlPlaneToEventCredential)
    : IRequest<CommandResult<ManagedInstanceRegistrationAcknowledgement>>;

